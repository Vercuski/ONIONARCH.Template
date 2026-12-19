#!/usr/bin/env bash
# Generates a solution from the ONIONARCH template for one option combination and verifies it:
#   1. builds with zero warnings (TreatWarningsAsErrors comes from Directory.Build.props)
#   2. all generated tests pass (when the test project is included)
#   3. no template directives (including //~ alternate-branch markers) survived generation
#   4. no identity leaks (ONIONARCH / Vercuski) remain
#   5. the generated .sln lists exactly the .csproj files on disk
#   7. generated JSON parses strictly, and host database settings match the generated providers
#   6. with every option on, the generated projects match the repo's real ONIONARCH.sln (drift guard)
#   8. with --source-generators, the analyzers report deliberate violations of each architecture rule
#   9. with --ci github, the pipeline passes actionlint and pins one factory release, and the compose file is valid
#      (needs actionlint and the docker CLI); CodeQL is on, or off with --codeql false; the image builds on the
#      chiseled base image
#
# Usage: verify-template.sh <case-name> [dotnet new options...]
#   e.g. verify-template.sh api-postgres --Database PostgreSql
# Requires the template to be installed: dotnet new install <repo>/source
set -euo pipefail

CASE="$1"; shift
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="${VERIFY_WORK_DIR:-${TMPDIR:-/tmp}/onionarch-verify}/$CASE"
NAME="Acme.Verify"

fail() { echo "FAIL [$CASE]: $*" >&2; exit 1; }

rm -rf "$WORK" && mkdir -p "$WORK"
dotnet new onionarch -n "$NAME" -o "$WORK" "$@" >/dev/null

cd "$WORK"

# 3. leftover template directives
if grep -rnE '^[[:space:]]*(//)?#(if|else|elseif|elif|endif)\b|<!--#(if|else|elseif|endif)|^[[:space:]]*//~' \
     --include='*.cs' --include='*.csproj' --include='*.json' --include='*.sln' --include='Dockerfile' --include='*.yml' --include='*.props' --include='*.md' . ; then
  fail "template directives left in generated output"
fi

# 4. identity leaks
# (Vercuski.BuildingBlocks package names are expected with --shared-packages.)
if grep -rniE 'onionarch|vercuski' . | sed -E 's/Vercuski\.BuildingBlocks//g; s#Vercuski/SoftwareFactory##g; s/Vercuski\.Factory\.Mcp//g' | grep -iE 'onionarch|vercuski' ; then
  fail "template identity leaked into generated output"
fi

# 5. solution <-> disk consistency
sln_projects=$(dotnet sln "$NAME.sln" list | grep -E '\.csproj$' | tr '\\' '/' | sort)
disk_projects=$(find . -name '*.csproj' -not -path '*/bin/*' -not -path '*/obj/*' | sed 's|^\./||' | sort)
[ "$sln_projects" = "$disk_projects" ] || fail "solution and disk disagree:
  sln:  $(echo $sln_projects)
  disk: $(echo $disk_projects)"

# 6. drift guard: with everything on, the template must reproduce the reference solution's projects
if [ "${VERIFY_EXPECT_REFERENCE_PROJECTS:-false}" = "true" ]; then
  ref_projects=$(dotnet sln "$REPO_ROOT/source/ONIONARCH.sln" list | grep -E '\.csproj$' | tr '\\' '/' | sed "s/ONIONARCH/$NAME/g" | sort)
  [ "$sln_projects" = "$ref_projects" ] || fail "template solution has drifted from source/ONIONARCH.sln:
  template:  $(echo $sln_projects)
  reference: $(echo $ref_projects)"
fi

# 7. generated JSON is valid, and each host's database configuration matches the generated providers
python3 - "$NAME" <<'PY' || fail "configuration check failed"
import json, pathlib, re, sys
name = sys.argv[1]

def strip_jsonc(text):
    # Remove // and /* */ comments outside of strings; anything left must be strict JSON
    # (so a dangling comma left behind by a removed block fails here).
    out, i, in_str = [], 0, False
    while i < len(text):
        c = text[i]
        if in_str:
            out.append(c)
            if c == "\\": out.append(text[i + 1]); i += 1
            elif c == '"': in_str = False
        elif c == '"': in_str = True; out.append(c)
        elif text.startswith("//", i): i = text.find("\n", i) - 1 if "\n" in text[i:] else len(text)
        elif text.startswith("/*", i): i = text.index("*/", i) + 1
        else: out.append(c)
        i += 1
    return "".join(out)

ok = True
for path in pathlib.Path(".").rglob("*.json"):
    if any(part in ("bin", "obj") for part in path.parts): continue
    try: json.loads(strip_jsonc(path.read_text(encoding="utf-8-sig")))
    except Exception as e: print(f"  invalid JSON: {path}: {e}"); ok = False

provider_project = {"MSSQL": "SqlServer", "POSTGRESQL": "PostgreSql", "MYSQL": "MySql"}
# The MySQL server version only exists for EF Core, which is present when the DbContexts are.
needs_server_version = pathlib.Path(f"{name}.Persistence.MySql").is_dir() and pathlib.Path(f"{name}.Persistence/Contexts").is_dir()
for settings in pathlib.Path(".").glob(f"{name}.Presentation.*/appsettings.json"):
    platform = json.loads(strip_jsonc(settings.read_text(encoding="utf-8-sig")))["DatabasePlatform"]
    for side in ("QueryDbPlatform", "CommandDbPlatform"):
        project = provider_project.get(platform[side].upper())
        if project is None or not pathlib.Path(f"{name}.Persistence.{project}").is_dir():
            print(f"  {settings}: {side}={platform[side]} has no generated provider project"); ok = False
    if ("MySqlServerVersion" in platform) != needs_server_version:
        print(f"  {settings}: MySqlServerVersion present={'MySqlServerVersion' in platform}, expected={needs_server_version} (MySQL provider with EF Core)"); ok = False
sys.exit(0 if ok else 1)
PY

# 1. build, zero warnings
build_log=$(dotnet build "$NAME.sln" -c Release 2>&1) || { echo "$build_log" | grep -E 'error|warning' | sort -u | head -20; fail "build failed"; }
grep -qE '^\s*0 Warning\(s\)' <<<"$build_log" || { echo "$build_log" | grep -E 'warning' | sort -u | head -20; fail "build produced warnings"; }

# 2. tests
if [ -d "$NAME.Tests" ]; then
  test_log=$(dotnet test "$NAME.sln" -c Release --no-build 2>&1) || { echo "$test_log" | grep -E 'Failed|error' | head -20; fail "tests failed"; }
  summary=$(echo "$test_log" | grep -E 'Passed!|Failed!' | sed -E 's/, Duration.*//; s/ +/ /g')
else
  summary="(no test project)"
fi

# 8. analyzers: plant one violation of each rule in the Persistence project, build it, and require every diagnostic
if grep -qs '^vbb_layers' .editorconfig; then
  persistence="$NAME.Persistence/$NAME.Persistence.csproj"
  if grep -q 'EntityFrameworkCore' "$persistence"; then forbidden="Microsoft.EntityFrameworkCore.DbContext"; else forbidden="Dapper.SqlMapper"; fi
  violations="$NAME.Persistence/ArchitectureViolations.cs"
  cat > "$violations" <<EOF
// Deliberate architecture violations, written and removed by verify-template.sh.
namespace $NAME.Domain.Leaks
{
    public static class Leak
    {
        public static object Outward($NAME.Application.Abstractions.ISender sender) => sender;
    }
}

namespace $NAME.Application.Leaks
{
    using $NAME.Application.Abstractions;

    public static class Uses
    {
        public static System.Type Forbidden() => typeof($forbidden);
    }

    public sealed record Ping : IAppRequest<int>;

    public sealed record Pong : IAppRequest<int>;

    public sealed record Poke : ICommandRequest<int>;

    public class PingHandler : IRequestHandler<Ping, int>
    {
        public Task<int> Handle(Ping request, CancellationToken cancellationToken) => Task.FromResult(1);
    }

    public sealed class PongProcessor : IRequestHandler<Pong, int>
    {
        public Task<int> Handle(Pong request, CancellationToken cancellationToken) => Task.FromResult(2);
    }

    public sealed class PokeHandler : ICommandHandler<Poke, int>
    {
        public Task<int> Handle(Poke request, CancellationToken cancellationToken) => Task.FromResult(3);
    }
}

namespace $NAME.Application.Features.First
{
    public sealed class Worker;
}

namespace $NAME.Application.Features.Second
{
    public static class Uses
    {
        public static object Other() => new First.Worker();
    }
}
EOF
  analyzer_log=$(dotnet build "$persistence" -c Release --no-incremental -p:TreatWarningsAsErrors=false 2>&1 || true)
  rm -f "$violations"
  for id in VBB1001 VBB1002 VBB1003 VBB1004 VBB1006 VBB1007; do
    grep -qE "ArchitectureViolations\.cs\([0-9]+,[0-9]+\): warning $id" <<<"$analyzer_log" \
      || { echo "$analyzer_log" | grep -E 'VBB|error' | sort -u | head -20; fail "analyzers did not report $id for its deliberate violation"; }
  done
  unexpected=$(echo "$analyzer_log" | grep -E 'warning VBB[0-9]{4}' | grep -v 'ArchitectureViolations\.cs' | sort -u || true)
  [ -z "$unexpected" ] || { echo "$unexpected"; fail "analyzers reported violations in the generated code itself"; }
  summary="$summary; analyzers reported all 6 planted violations"
fi

# 9. --ci github: the pipeline passes actionlint and pins one factory release, and the compose file is valid
pipeline=.github/workflows/pipeline.yml
if [ -f "$pipeline" ]; then
  actionlint="${ACTIONLINT:-actionlint}"
  command -v "$actionlint" > /dev/null \
    || fail "actionlint is needed to check $pipeline (https://github.com/rhysd/actionlint, or set ACTIONLINT to its path)"
  "$actionlint" "$pipeline" || fail "actionlint reported problems in $pipeline"
  refs=$(grep -E '^[[:space:]]*uses:' "$pipeline" | sed -E 's/^[[:space:]]*uses:[[:space:]]*//' | tr -d '\r')
  echo "$refs" | grep -qvE '^Vercuski/SoftwareFactory/\.github/workflows/(dotnet-ci|container|deploy-compose)\.yml@' \
    && fail "the pipeline calls something other than the factory's reusable workflows: $(echo $refs)"
  [ "$(echo "$refs" | sed 's/.*@//' | sort -u | wc -l | tr -d ' ')" = 1 ] \
    || fail "the pipeline does not pin a single factory release: $(echo $refs)"
  pipeline_summary="pipeline pins $(echo "$refs" | head -1 | sed 's/.*@//')"
  # CodeQL: --codeql false passes codeql: false to the CI workflow; otherwise the input is left at its default (on).
  # security-events: write stays either way, because GitHub checks the permissions of every called job.
  grep -qE '^[[:space:]]*security-events:[[:space:]]*write' "$pipeline" || fail "the pipeline's ci job lost security-events: write"
  if [[ " $* " == *" --codeql false "* ]]; then
    grep -qE '^[[:space:]]+codeql:[[:space:]]*false' "$pipeline" || fail "--codeql false, but the pipeline does not set codeql: false"
    pipeline_summary="$pipeline_summary, CodeQL off"
  else
    grep -qE '^[[:space:]]+codeql:' "$pipeline" && fail "the pipeline sets codeql, but --codeql false was not given"
    pipeline_summary="$pipeline_summary, CodeQL on"
  fi
  project=$(sed -nE 's/^[[:space:]]*project:[[:space:]]*//p' "$pipeline" | tr -d '\r')
  if [ -n "$project" ]; then
    [ -f "$project" ] || fail "the pipeline builds an image from $project, which was not generated"
    grep -qE '^[[:space:]]+container-family:[[:space:]]*resolute-chiseled-extra[[:space:]]*$' "$pipeline" \
      || fail "the pipeline's container job does not build on the chiseled image (container-family: resolute-chiseled-extra)"
    [ -f deploy/docker-compose.yml ] || fail "the pipeline deploys, but deploy/docker-compose.yml was not generated"
    health=$(sed -nE 's|^[[:space:]]*health-url:[[:space:]]*http://localhost:8080(/[^[:space:]]*).*|\1|p' "$pipeline" | sort -u | tr -d '\r')
    [ "$(echo "$health" | wc -l | tr -d ' ')" = 1 ] && [ -n "$health" ] || fail "the pipeline's health-url is not one local path: $health"
    grep -rqE "MapHealthChecks\(\"$health\"" --include='*.cs' . || fail "the pipeline checks $health, which the app does not map"
    env_file=$(mktemp)
    printf 'API_IMAGE=ghcr.io/acme/verify:sha-0\nDB_PASSWORD=Verify-only-1x\n' > "$env_file"
    docker compose --env-file "$env_file" -f deploy/docker-compose.yml config --quiet \
      || { rm -f "$env_file"; fail "docker compose rejected deploy/docker-compose.yml"; }
    rm -f "$env_file"
    pipeline_summary="$pipeline_summary, deploys $(basename "$project" .csproj) checking $health, compose file valid"
  else
    [ ! -e deploy ] || fail "the pipeline does not deploy, but deploy/ was generated"
    pipeline_summary="$pipeline_summary, build and test only"
  fi
  summary="$summary; $pipeline_summary"
elif [ -e deploy ]; then
  fail "deploy/ was generated without a pipeline"
fi

# 10. --agents: the agent files reference only files that were generated, the skills are well formed, the rule list
#     matches whether the analyzers are on, and nothing points back at the factory repository or the template
if [ -f AGENTS.md ]; then
  agents_summary=$(python3 - "$NAME" <<'PY'
import json, pathlib, re, sys
name = sys.argv[1]
root = pathlib.Path(".")
errors = []
files = [p for p in [root / "AGENTS.md", root / "CLAUDE.md"] if p.exists()] + sorted(root.glob(".claude/skills/*/SKILL.md"))

# .mcp.json starts the factory's MCP server on this folder
server = json.loads((root / ".mcp.json").read_text(encoding="utf-8"))["mcpServers"]["factory"]
args = server.get("args", [])
if server.get("type") != "stdio" or "Vercuski.Factory.Mcp" not in args or args[args.index("--workspace") + 1:][:1] != ["."]:
    errors.append(".mcp.json does not start Vercuski.Factory.Mcp with --workspace .")

# every path the files name exists
path = re.compile(r"`((?:" + re.escape(name) + r"\.|\.github/|deploy/|\.claude/)[^`\s]*|AGENTS\.md|CLAUDE\.md|\.mcp\.json|\.editorconfig|Directory\.(?:Build|Packages)\.props)`")
for f in files:
    for ref in sorted(set(path.findall(f.read_text(encoding="utf-8")))):
        if "<" in ref or "*" in ref:
            continue
        # A folder (written with a trailing /) may be empty and so not generated; its project must be.
        target = ref.split("/")[0] if ref.endswith("/") and ref.startswith(name + ".") else ref.rstrip("/")
        if not (root / target).exists():
            errors.append(f"{f} names {ref}, which was not generated")

# skills: frontmatter, and CLAUDE.md names exactly the skills that exist
skills = sorted(p.parent.name for p in root.glob(".claude/skills/*/SKILL.md"))
for skill in skills:
    text = (root / ".claude" / "skills" / skill / "SKILL.md").read_text(encoding="utf-8")
    m = re.match(r"---\nname: ([a-z0-9-]+)\ndescription: ([^\n]+)\n---\n", text.replace("\r\n", "\n"))
    if not m:
        errors.append(f"{skill}: SKILL.md does not start with name and description frontmatter")
    elif m.group(1) != skill or not 40 <= len(m.group(2)) <= 1024:
        errors.append(f"{skill}: frontmatter name '{m.group(1)}' or description length {len(m.group(2))} is wrong")
if (root / "CLAUDE.md").exists():
    named = sorted(set(re.findall(r"`((?:add|fix)-[a-z-]+)`", (root / "CLAUDE.md").read_text(encoding="utf-8"))))
    if named != skills:
        errors.append(f"CLAUDE.md names skills {named}, but .claude/skills has {skills}")
    if "\n@AGENTS.md\n" not in (root / "CLAUDE.md").read_text(encoding="utf-8").replace("\r\n", "\n"):
        errors.append("CLAUDE.md does not import @AGENTS.md")
elif skills or (root / ".claude").exists():
    errors.append(".claude/ was generated without CLAUDE.md")
for f in files:
    for skill in set(re.findall(r"`((?:add|fix)-[a-z]+(?:-[a-z]+)+)` skill", f.read_text(encoding="utf-8"))):
        if (root / "CLAUDE.md").exists() and skill not in skills:
            errors.append(f"{f} points at the {skill} skill, which was not generated")
        if not (root / "CLAUDE.md").exists():
            errors.append(f"{f} points at the {skill} skill, but this agent choice has no skills")

# the VBB rules are listed exactly when the analyzers are on
analyzers = (root / ".editorconfig").exists() and "vbb_layers" in (root / ".editorconfig").read_text(encoding="utf-8")
ids = sorted(set(re.findall(r"\bVBB\d{4}\b", (root / "AGENTS.md").read_text(encoding="utf-8"))))
if analyzers and len(ids) < 11:
    errors.append(f"the analyzers are on, but AGENTS.md lists only {ids}")
if not analyzers:
    for f in files:
        if re.search(r"\bVBB\d{4}\b|explain_rule|fix-analyzer-findings", f.read_text(encoding="utf-8")):
            errors.append(f"{f} talks about VBB rules, but the analyzers are off")

# no factory-repository paths, placeholders or template markers
leak = re.compile(r"\.\./|src/Factory|agents/(vsca|onion)|docs/[a-z-]+\.md|Factory\.Cli|<Service>|<!--#|-->")
for f in files + [root / ".mcp.json"]:
    for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
        if leak.search(line):
            errors.append(f"{f}:{n}: {line.strip()}")

if errors:
    print("\n".join(errors), file=sys.stderr)
    sys.exit(1)
print(f"agent files: AGENTS.md, {'CLAUDE.md, ' if (root / 'CLAUDE.md').exists() else ''}{len(skills)} skills, {len(ids)} rules")
PY
  ) || fail "agent files check failed"
  summary="$summary; $agents_summary"
elif [ -e .mcp.json ] || [ -e CLAUDE.md ] || [ -e .claude ]; then
  fail "agent files were generated without AGENTS.md"
fi

echo "PASS [$CASE] $(echo "$sln_projects" | wc -l | tr -d ' ') projects; $summary"

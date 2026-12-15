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
     --include='*.cs' --include='*.csproj' --include='*.json' --include='*.sln' --include='Dockerfile' --include='*.props' . ; then
  fail "template directives left in generated output"
fi

# 4. identity leaks
# (Vercuski.BuildingBlocks package names are expected with --shared-packages.)
if grep -rniE 'onionarch|vercuski' . | sed -E 's/Vercuski\.BuildingBlocks//g' | grep -iE 'onionarch|vercuski' ; then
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
echo "$build_log" | grep -qE '^\s*0 Warning\(s\)' || { echo "$build_log" | grep -E 'warning' | sort -u | head -20; fail "build produced warnings"; }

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
    echo "$analyzer_log" | grep -qE "ArchitectureViolations\.cs\([0-9]+,[0-9]+\): warning $id" \
      || { echo "$analyzer_log" | grep -E 'VBB|error' | sort -u | head -20; fail "analyzers did not report $id for its deliberate violation"; }
  done
  unexpected=$(echo "$analyzer_log" | grep -E 'warning VBB[0-9]{4}' | grep -v 'ArchitectureViolations\.cs' | sort -u || true)
  [ -z "$unexpected" ] || { echo "$unexpected"; fail "analyzers reported violations in the generated code itself"; }
  summary="$summary; analyzers reported all 6 planted violations"
fi

echo "PASS [$CASE] $(echo "$sln_projects" | wc -l | tr -d ' ') projects; $summary"

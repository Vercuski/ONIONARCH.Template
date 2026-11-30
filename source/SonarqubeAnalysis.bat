dotnet sonarscanner begin /k:"OnionArch" /d:sonar.host.url="http://localhost:9000" /d:sonar.token="sqp_b57398350d3fdfd56a962c5d840b9125a2892a18" /d:sonar.cs.dotcover.reportsPaths=dotCover.Output.html
dotnet build --no-incremental
dotcover.exe analyse .\coverConfig.xml
dotnet sonarscanner end /d:sonar.token="sqp_b57398350d3fdfd56a962c5d840b9125a2892a18"
pause

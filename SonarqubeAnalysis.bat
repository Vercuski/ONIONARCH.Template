dotnet sonarscanner begin /k:"OnionArch-Template" /d:sonar.host.url="http://localhost:9000"  /d:sonar.token="sqp_baff5c3514d82eafa0dad95bc3f51eb28d1685d2"
dotnet build ./source/ONIONARCH.sln
dotnet sonarscanner end /d:sonar.token="sqp_baff5c3514d82eafa0dad95bc3f51eb28d1685d2"
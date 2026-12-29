# On The Way Desktop

This is the first executable Windows prototype for the On The Way school bus tracker.

It demonstrates the parent, driver and district views using local demo data:

- Parent: arrival estimate and student status
- Driver: stop roster and boarding/drop-off workflows
- District: school, bus and student operation summaries

## Build

```bash
dotnet restore OTWApp/OTWApp.csproj
dotnet build OTWApp/OTWApp.csproj -c Release
dotnet publish OTWApp/OTWApp.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/win-x64
```

The result is `publish/win-x64/OnTheWay.exe`.

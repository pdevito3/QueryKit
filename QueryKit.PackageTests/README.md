# Package tests

`run.sh` packs QueryKit, copies this folder to a new temporary folder, and builds and runs each app there with each SDK in the list.
The apps get QueryKit from the packed file only. The temporary folder also holds the package cache of NuGet, so the tests do not
change yours.

```bash
QueryKit.PackageTests/run.sh                     # SDK 10.0.405 and 11.0.101
QueryKit.PackageTests/run.sh 10.0.404            # one SDK
```

| App | It proves that |
|---|---|
| `Direct` | The generator runs in an app that references the package |
| `ThroughProject` | It also runs in an app that references a project that references the package |
| `ThroughPackage` | It also runs in an app that references a package that depends on the package |
| `Razor/App` | The analyzer reports the types that only Razor code or another generator names, and the app works after the fix |
| `Shop/Web` | An app works when its entities, its repository interface, and its filters are in different projects, and the build reports a type that it cannot see |
| `FSharp/App` | An F# app gets its metadata from a C# project |

`Probe` compiles `QueryKit.Generator.Tests/Probe.cs`. The apps reference its DLL as a file, because a project reference would bring
the generator to an app by another way.

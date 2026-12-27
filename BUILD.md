# Building the KK Unity 5.6 source overlays

Use all three `unity-5.6-beta.1` source tags. The development branch in each repository is `unity-5.6`. Do not build from the KKS default branches.

| Checkout | Owned files |
| --- | --- |
| [TomRenderInfrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/unity-5.6-beta.1) | Shared Core, BSDF and TomX helpers, probes and SH, planar and screen reflections, Lighting Probes, validation, packaging |
| [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/tree/unity-5.6-beta.1) | BSDF shaders, legacy includes, physical tables, area light and ME definitions |
| [TomshadersX](https://github.com/tomTom1010-IEE/TomshadersX/tree/unity-5.6-beta.1) | TomX shaders, ME definitions and character helper shaders |

These are **source overlays**, not complete Unity projects. The helper bundle in TomRender.Core embeds the compatible private shaders from all three checkouts. A partial build from one checkout is not the complete system.

## Local prerequisites

- Windows with D3D11, Unity 5.6.2f1 Editor and a matching KoikatsuModdingTools SDK. The two SDK inputs are `Assets/Scripts/ItemComponent.cs` and `ProjectSettings/ProjectVersion.txt`. The player audit compares the serialized Studio item schema with the host.
- A local Koikatu installation with CharaStudio managed assemblies and KK editions of BepInEx 5, KKAPI, MaterialEditor and BepisPlugins. See [reference locations](Source/TomKK56/Build/Build-Runtime.ps1). Game and SDK files are not distributed.
- PowerShell 7.2+, .NET SDK with Roslyn, Python 3.9+ with UnityPy (tested with 1.25.4) and lz4. Supply the path containing the UnityPy package. No dependency downloads or game deployment are part of the build.

## Example (PowerShell)

Use a short local path. Place the three checkouts side by side. Adjust the paths and CPU affinity for your system. The source assembly step only accepts a new destination; the separate work directory is reusable.

```powershell
Set-Location C:\Src\TomRenderInfrastructure
.\Prepare-KK56.ps1 -BSDF ..\TomBSDF -TomX ..\TomshadersX -ModdingTools C:\SDK\KoikatsuModdingTools -Destination C:\KK56\src
Set-Location C:\KK56\src\Source\TomKK56
python -B Build\identity.py
$params = @{
    Work = 'C:\KK56\work'
    Unity = 'C:\Unity\5.6.2f1\Editor\Unity.exe'
    GameRoot = 'C:\Games\Koikatu'
    UnityPy = 'C:\Tools\UnityPy\Lib\site-packages'
    Output = 'C:\KK56\dist'
    Workers = 12
    CpuMask = 65535
}
.\Build\Build-KK56.ps1 @params -Step All
```

The example uses 12 workers and the first 16 logical CPUs; these numbers are not a topology detector. Reduce concurrency on smaller hosts. Keep the same worker count when resuming prewarm.

- `Helpers` builds the private bundle. `Runtime` compiles 10 DLLs. Do not distribute CheckOnly builds.
- `Prewarm` schedules 2,476 ForwardBase/ForwardAdd requests. `Content` builds all passes. Retain the isolated shader caches on compiler failure. Retry only the necessary steps using the same Work directory, then repeat Verify. Do not strip variants or substitute compiled bytecode.
- `Verify` checks host references and item serialization, shader contracts, actual compiled variants and sibling equivalence, then runs isolated Play Mode tests. The audited bundles, DLLs and proof must agree before packaging. This is not an automated in-game Studio test.
- Each of `TomRenderInfrastructure`, `TomBSDF` and `TomShadersX` under Output contains its own public ZIP and SHA256SUMS.txt. Do not upload intermediate zipmods, work directories, logs or private test captures. Keep the same tag across the three releases.

The snapshot covers 29 public shaders, 2,764 per-shader ME declarations and eight Studio items. `Inputs/KKS-contract.json` and `Inputs/KKS-defaults.json` are reference inputs, not files to regenerate from the port to make differences disappear. Do not assume that matching extension records make native scene PNGs interchangeable.

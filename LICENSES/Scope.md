# Unity 5.6 Beta 1: source and notices

[Corresponding source at the release tags](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/unity-5.6-beta.1): [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/tree/unity-5.6-beta.1) · [Tom Shaders X](https://github.com/tomTom1010-IEE/TomshadersX/tree/unity-5.6-beta.1) · [Tom Render Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/unity-5.6-beta.1).

- The root LICENSE is GNU AGPL version 3. It covers new integration, build and test infrastructure, Core and probe services. TomX code retains its project AGPL-3.0 terms and the original notice in TomShadersX-MIT-Upstream.txt.
- The BSDF module and its inherited companion code retain the MIT permission notice in TomBSDF-module.txt. Bundling modules together does not remove their notices.
- Rectangle lighting uses data from *Real-Time Polygonal-Light Shading with Linearly Transformed Cosines*, Eric Heitz, Jonathan Dupuy, Stephen Hill and David Neubelt, ACM Transactions on Graphics 35(4), 2016. [Project](https://eheitzresearch.wordpress.com/415-2/). See LTC-LICENSE.txt.
- No game, Unity editor or third-party plugin binaries are distributed as dependencies. Obtain the KK host, editor, modding SDK and plugins separately.

The three repositories use the same tag. See the Infrastructure build guide for assembling their source overlays. This distribution does not include scene or character cards.

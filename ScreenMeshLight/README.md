# Screen Mesh Light

[Download the complete package](./ScreenMeshLight.zip) · [Screen setup instructions](../README.md#screen-mesh-light) · [RED_SIM 3.0.1 base](https://github.com/REDSIM/VRCLightVolumes/tree/v.3.0.1)

The ZIP is the installable build. It contains a single embedded Unity package with the mesh-light changes, including the manager, atlas bridge, shaders and editor tools. The repository root remains a separate 2.x project. Do not put the Source folder into Assets.

The [screen wizard](./Source/Scripts/Editor/ScreenMeshLight.cs) uses the existing realtime mesh-light builder. It subdivides triangles into up to 128 sampled sections, even on a two-triangle quad. The default configuration uses a 32³ grid, a 15 Hz update target and the low-cost L0 path. The mesh is prepared in world space at setup. The input texture updates live. This is intended for stationary screens with consistent winding. Use the advanced dome wizard for closed displays.

### Build from source

Source contains only the new and modified files relative to RED_SIM’s MIT-licensed package, including the supporting runtime and editor dependencies. The build script leaves out the upstream example scenes. It requires Python 3 and a separate checkout of the base version with Git LFS assets downloaded.

```sh
git clone --depth 1 --branch v.3.0.1 https://github.com/REDSIM/VRCLightVolumes.git base-301
git -C base-301 lfs pull
python ScreenMeshLight/build.py base-301
```

### Editor smoke test

Use a disposable VRChat Worlds project. Install the ZIP and copy [MeshScreenTest.cs](./Tests/MeshScreenTest.cs) into the embedded package's Scripts/Editor folder. Run Unity 2022.3 with `-batchmode -quit -projectPath <test-project> -executeMethod MeshScreenTest.Run -logFile <log-path>`. Look for `SCREEN_TEST_OK`. The test creates a quad and render texture, checks the shader and manager connections and runs setup twice. It creates test assets that should stay out of production worlds.

[MIT license and RED_SIM attribution](./LICENSE.md)

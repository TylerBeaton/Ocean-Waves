# Ocean Waves

A standalone Unity sandbox for building and comparing ocean wave fields. The preview shows a 72 m water patch with a grid material and fixed camera. It uses Unity 6000.5.7f1 and URP 17.5.0.

## Try the wave layers

1. Add this project in Unity Hub and open `Assets/OceanWaves/Scenes/OceanWaves.unity`.
2. Select **Water Surface** and find **Wave Layers** in the **Ocean Surface** Inspector. Press **Play** to watch the waves move.
3. The scene starts with **Crossed Sine** enabled. Enable **JONSWAP** to superimpose it, or disable **Crossed Sine** to see JONSWAP by itself. **Weight** multiplies each layer's vertical displacement.
4. Use **Add Layer…** to create a Sine or JONSWAP asset or assign an existing one. Use the arrows to reorder entries and the × to remove an entry from the surface. Expand a row to edit its asset settings inline. Asset edits are shared by every surface that references the asset and can persist when leaving Play Mode. Enable flags and weights belong to each surface.

| Starter layer | Inspector settings | Defaults |
| --- | --- | --- |
| Crossed Sine | Each component has amplitude, wavelength, world XZ direction, speed, and phase | Two 20 m waves with 0.5 m amplitude along world +Z and +X |
| JONSWAP | Significant wave height, peak period, travel heading, and seed | 1.2 m, 3.6 s, 25° clockwise from +Z, seed 10 |

JONSWAP models a developing wind sea with energy concentrated near its dominant frequency. The layer sums 32 seeded sine components with deep-water dispersion and normalizes their variance to the configured significant wave height. [Hasselmann et al., 1973](https://repository.tudelft.nl/record/uuid:f204e188-13b9-49d8-a6dc-4fb7c20562fc)

## Extend the sampler

`WaveLayer` is the ScriptableObject base for a wave model. Implement `SampleDisplacement(Vector2 worldXZ, float simulationTime)` to return vertical displacement in metres. The Inspector discovers concrete subclasses for its **Add Layer…** menu. `WaveLayerStack` adds the weighted displacements, and `OceanSurface.SampleHeight` adds the neutral waterline once. The mesh and any other caller use the same explicit world-space position and simulation time. Unity +Y is up and one Unity unit is one metre.

The starter scene and wave settings were adapted from Ocean Motion's water experiment. The standalone project carries its own sampler, assets, and URP configuration.

## Verification

Unity checks compared both starter layers against the original water preview, verified weighted composition and live parameter updates, and exercised the Inspector's add, reorder, and remove operations. The combined surface rendered and animated for six seconds in Play Mode.

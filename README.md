# Ocean Waves

A standalone Unity sandbox for building and comparing ocean wave fields. The preview shows a 72 m water patch with a grid material and fixed camera. It uses Unity 6000.5.7f1 and URP 17.5.0.

## Goal

This project is intended to explore creating a package for Unity. And with that, I figured why not try and create a suite of tools for creating waves that are both deterministic and vice-versa. It includes various spectra that can be combined in a layer-based system with parameter controls that can be queued such as in a timeline for repeatable scenarios or events.

Rendering and visual effects (particles...etc) will be an important part of this project however it is secondary to the geometry and interaction of the waves themselves.

## AI-Assisted Development (Updated)

I use AI-assisted tools throughout Ocean Waves to help plan and coordinate milestones, research technical questions, compare possible approaches, develop and review code, and maintain project documentation.

AI is particularly useful as a technical collaborator and auditor. It helps me challenge assumptions, inspect code, identify missing tests, compare documentation with the implementation, and highlight potential risks involving physics, control systems, hardware, power, and safety.

Whether code is written directly by me or developed with AI assistance, I am responsible for every change I accept into this project. I review AI-assisted code, ensure that I understand it, and evaluate it against the same standards of correctness, quality, safety, and maintainability as any other contribution.

AI output is treated as a recommendation or hypothesis—not as proof that something works. Final design decisions remain human decisions, and hands-on testing in Unity or on physical hardware is required before a milestone is considered complete. AI-generated conclusions do not replace testing, measurements, engineering judgment, physical validation, or safe operating limits.

## Try the wave layers

1. Add this project in Unity Hub and open `Assets/OceanWaves/Scenes/OceanWaves.unity`.
2. Select **Water Surface** and find **Wave Layers** in the **Ocean Surface** Inspector. Press **Play** to watch the waves move.
3. The scene starts with **Crossed Sine** enabled. Enable **JONSWAP** or **Gerstner Swell** to layer it over the baseline. To preview one layer on its own, enable just that layer. **Weight** scales each layer's displacement.
4. Use **Add Layer…** to create a Sine, JONSWAP, or Gerstner asset or assign an existing one. Use the arrows to reorder entries and the × to remove an entry from the surface. Expand a row to edit its asset settings inline. Asset edits are shared by every surface that references the asset and can persist when leaving Play Mode. Enable flags and weights belong to each surface.

| Starter layer | Inspector settings | Defaults |
| --- | --- | --- |
| Crossed Sine | Each component has amplitude, wavelength, world XZ direction, speed, and phase | Two 20 m waves with 0.5 m amplitude along world +Z and +X |
| JONSWAP | Significant wave height, peak period, travel heading, and seed | 1.2 m, 3.6 s, 25° clockwise from +Z, seed 10 |
| Gerstner Swell | Amplitude, wavelength, steepness, travel heading, and phase | 0.8 m, 14 m, 0.9, 35° clockwise from +Z, 0 rad |

JONSWAP models a developing wind sea with energy concentrated near its dominant frequency. The layer sums 32 seeded sine components with deep-water dispersion and normalizes their variance to the configured significant wave height. [Hasselmann et al., 1973](https://repository.tudelft.nl/record/uuid:f204e188-13b9-49d8-a6dc-4fb7c20562fc)

Gerstner moves the surface horizontally as well as vertically. Steepness scales the horizontal motion, pulling the surface grid closer together at crests. A setting of zero gives a vertical cosine wave. Wavelength sets the travel speed through deep-water dispersion and has a 3 m minimum for the preview grid. [Tessendorf's ocean simulation notes](https://jtessen.people.clemson.edu/reports/papers_files/coursenotes2002.pdf)

## Extend the sampler

`WaveLayer` is the ScriptableObject base for a wave model. Implement `SampleDisplacement(Vector2 worldXZ, float simulationTime)` to return vertical displacement in metres at the undisplaced world XZ coordinate. The Inspector discovers concrete subclasses for its **Add Layer…** menu. A layer can also provide a horizontal offset and a bound on its horizontal slope. Unity +Y is up and one Unity unit is one metre.

`WaveLayerStack` adds the weighted offsets in the shared reference coordinates. It limits the combined horizontal slope to 0.75 so the displaced mesh stays single-valued. `OceanSurface.SampleHeight` accepts a fixed world XZ coordinate, inverts that horizontal mapping, and adds the neutral waterline once. The renderer uses the forward mapping at the same simulation time.

The starter scene and wave settings were adapted from Ocean Motion's water experiment. The standalone project carries its own sampler, assets, and URP configuration.

## Verification

Unity checks compared both starter layers against the original water preview, verified weighted composition and live parameter updates, and exercised the Inspector's add, reorder, and remove operations. The combined surface rendered and animated for six seconds in Play Mode.

Gerstner checks preserved the original Sine and JONSWAP sample heights, verified deep-water travel and zero steepness, and compared rendered vertices to fixed-XZ height samples for a high-weight mixed sea. The preset rendered with horizontal and vertical motion for six seconds in Play Mode.

## Water surface shader and debug views

Assign `Assets/OceanWaves/Materials/WaterSurface.mat` (shader **Ocean Waves/Water Surface**) to the surface's MeshRenderer. It shades deep-to-shallow colour, Fresnel environment reflection, sun glint, and foam. The surface mesh carries per-vertex diagnostics: the Jacobian of the horizontal wave mapping, breaking progress from any `BreakingWaveLayer`, and still-water depth. Foam is driven by Jacobian compression plus breaking progress.

Pick **Debug View** on the Ocean Surface Inspector (or set `OceanSurface.ActiveDebugView`) to replace shading with a diagnostic:

| View | Shows |
| --- | --- |
| Jacobian | Green = undisturbed (1), yellow to red = crest compression, magenta = folded surface (negative), blue = stretched. White contour = foam threshold, black contour = J = 0 |
| Breaking Progress | 0 to 1 heat ramp with contour bands at 0.2 steps |
| Foam Mask | Final foam coverage |
| Height | Blue below, red above the waterline (range set on the material) |
| Normal / Slope | World normal, and rise over run as a heat ramp |
| Water Depth | Still-water depth from bathymetry, shallow = hot |

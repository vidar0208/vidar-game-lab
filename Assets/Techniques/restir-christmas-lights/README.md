# ReSTIR direct light: 1,000 bulbs on a Christmas tree

![preview](preview.jpg)

1,000 real bulbs on one tree, but each pixel gets one or two shadow rays. Top: one bulb at random, 875% error. Bottom: ReSTIR keeps a good pick from last frame, 53%, in 1.7 ms.

## The setup

A room, a cone tree and 1,000 point bulbs in five colours, running a chase so their brightness changes every frame. Direct light only.

The reference gives every bulb its own shadow ray: 1,000 rays per pixel, 44 ms at 1080 × 640 on an M4 Mac mini. The shadows are exact: the room is planes, boxes and a cone, ray traced in a compute shader.

Error = RMS of each pixel's brightness against the reference, divided by the mean brightness.

## One bulb at random

Pick 1 of the 1,000, shade it, multiply by 1,000 because it had a 1-in-1,000 chance. On average that's right.

But most picks are far, dim bulbs, and now and then a pixel picks one 5 cm away that is hundreds of times brighter. So the screen is fireflies: 875%.

## RIS: best of 32

Look at 32 random bulbs first, but don't trace them. Just estimate how bright each would be here from distance and angle, which is cheap.

Keep one of them with a chance proportional to that estimate, then scale it by (sum of estimates) / (32 × its estimate) so the average stays right. Still one shadow ray: 169%.

## ReSTIR: keep the pick

The 32 candidates fit in a "reservoir": the chosen bulb, the sum of weights and the count. Two reservoirs merge like two piles of candidates, so next frame I merge the 32 fresh ones with last frame's reservoir, re-weighed with this frame's brightness. The count is capped at 640 so it keeps up with the chase.

But a pick in shadow would stick around. So the fresh pick gets a shadow ray first, and a shadowed one gets weight 0. That's the second ray: 53%, 1.70 ms. Overall brightness within 0.01% of the reference.

## The spatial half didn't pay off here

ReSTIR also merges 5 neighbouring pixels' reservoirs. Fast version: 56% error, and the whole picture 14% too dark, because a neighbour's bulb can be hidden from this pixel by the tree, and with 1,000 bulbs shadow edges are everywhere.

Exact version (count only neighbours that can see the chosen bulb): brightness right, but 10 more shadow rays, 2.93 ms and fireflies, 183%. So the video runs last-frame reuse only.

## Limits

Still grainy at one bulb per pixel: games put a denoiser after it.

Still camera, so last frame's reservoir sits on the same pixel. A moving camera needs motion vectors and a check that it's the same surface.

Bulb falloff is clamped at 5 cm in every row and the reference.

## Credits

Method: Bitterli, Wyman, Pharr, Shirley, Lefohn, Jarosz, "Spatiotemporal reservoir resampling for real-time ray tracing with dynamic direct lighting" (SIGGRAPH 2020): RIS, reservoirs, temporal reuse with visibility reuse, and the spatial reuse tested in both its biased and unbiased forms.

Code reused: no. Compute shader, analytic room tracer, bulbs and measurements written from the paper. No RTXDI code, no external assets.

Engine: Unity 6.3 LTS, Universal Render Pipeline 17.3, Metal. Needs compute shaders; no hardware ray tracing (the room is traced analytically).

No external models or textures: room, tree and bulbs are built from code.

Spatial reuse is off in the scene, as in the video; the command-line flag `-p206spatial` turns on the biased version in `Restir.compute`. `Restir_spatial_unbiased.compute.txt` is a drop-in replacement for `Restir.compute` with the unbiased spatial pass measured in the text (neighbours count only if they can see the chosen bulb). It is kept as .txt so Unity does not compile two copies of the same kernels.

## Files

- `Editor/BuildScene.cs`
- `Restir.compute`
- `RestirDirector.cs`
- `Restir_spatial_unbiased.compute.txt`
- `Show.shader`

## Build the scene

In the Unity editor: **Vidar Game Lab > Techniques**, then **Build** next to `restir-christmas-lights`. From the command line: `tools/capture.sh restir-christmas-lights GameTech.Posts.RestirLightsScene.Build`.

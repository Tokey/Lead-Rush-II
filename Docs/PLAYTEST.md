# Playtest list

Everything here is built and tested by the machine. Only the owner's eyes, ears and hands can close it.
One match on each map and five minutes in the menus are enough. Answer with the numbers that are wrong, for example "4 and 12, the rest is fine". Everything else is then closed on the [board](../AGENT_COORDINATION.md).

Play folder build of 2026-12-26 or newer.

## The gun

1. **Recoil.** Strong, but you can hold it. The FAL and the AK-74N no longer run away. Every shot is a little different. (B233, B251, B265, B308)
2. **Reload and switching.** The tactical reload is one motion. Nothing jerks between sprint, aim, reload and hip. The gun is looked at once at the start of a match. (B218, B372)
3. **Gun at a wall.** Changed in Alpha 1.10, see point 30.
4. **Sights.** Iron sights are clear, the glare of the red dot and the holo looks real, the ACOG is not too dark at night, target sharp and gun soft. (B164, B166, B234, B246, B310, B314, B371)
5. **Shots and hits.** Thin tracers, fine particles, rounds land where the mark is, also while strafing. (B171, B172, B237, B254, B387)
6. **Gun surface.** Metal, wear, blood and water that run, glow after long fire, the flash lights up gun and hands. (B216, B242, B264, B269, B342)
7. **Balance.** The guns kill about equally fast with your accuracy. (B368)

## The body

8. **Legs and hits.** Walking, sprinting and stopping look right, a hit shakes the picture and not the aim, soldiers flinch where they are hit. (B60e, B219, B274, B275, B318, B354)

## Sound

9. **Guns with and without a suppressor**, the pistol included. (B298, B302, B309, B316, B358)
10. **Hit, headshot and kill sounds, steps of others.** (B225, B240, B241, B292, B293, B313)
11. **Thunder, lightning, grenades, breaking glass.** (B289, B305, B328)
12. **Music.** Composed live from what happens in the match. (B369)

## The world

13. **Weather and light.** Clear is bright and golden, a storm is really dark, rain looks and feels wet. (B238, B286, B306, B343, B345)
14. **Lamps and sparks.** Flicker, short circuits, patterns of light, glow sticks and flares. (B304, B344, B346, B349, B351)
15. **The big event** at 50 to 60 % of a match: storm, lightning, fall, fires, rubble. One on each map. (B363, B376)
16. **Walls, bricks, rails, craters, roofs.** They break where they are hit, and look real when broken. New: shoot or blast away the wall beside a door and the piece over it comes down. Three or four grenades along the long side of a hall bring a part of its roof down. (B324, B327, B329, B377, B378)
17. **Dust and ground fog.** They flow, fill rooms, and move away from people and shots. (B296, B301, B362, B383)
18. **The burning crater** outside the old edge of each map. (B384)
19. **Detail of the maps.** Nothing pops when you come nearer. New: wrecked cars, bus, tram and truck, chimneys, silos, and broken towers behind Deadsector. (B252, B253, B255, B315, B323, B325, B326, B335, B347, B381, B382)
20. **Soldiers in the dark.** Easy enough to see, and still real. (B370)

## Death and replay

21. **Death view and killcam.** The picture goes dark slowly with the body, then turns black and white. The killcam shows what the killer saw, a grenade kill follows the grenade. (B207, B272, B303, B311, B332)

## Screen and menus

22. **Frame rate.** Smooth at your settings with G-SYNC, frame generation, Reflex and frame warp. HDR is right. The look without DLSS 5 is good. (B259, B260, B261, B262, B283, B290, B333, B336, B337, B348, B386, B388)
23. **Menus and HUD.** All texts readable, map with ammo and grenades, grenade warning, chat, order wheel on V, camera of the main menu, icon. The boot screen shows its bar at once, and the menu is there after a few seconds. (B196, B224, B243, B266, B282, B299, B319, B322, B331, B374, B375, B379, B380)

## Bots and studies

24. **Bots.** Your score swings between 40 and 55 % in an adaptive match, Recruit is easy, the robots are as strong as the others, all of them throw grenades, the TOKEY FIT bot feels like you, the bots of the language model act like different people. (B356, B357, B367, B385, B389)
25. **Studies.** The queue of 12 matches with the MK18, the Turing test side by side with 2 minutes for each pair. (B365, B366, B373)
26. **Two PCs.** A match with a second person. Walls, props and lamps break in the same places on both, the big event too, and a grenade goes off in the same place on both. (B320, B321, B329, B392)

## Alpha 1.10

These need Alpha 1.10 or newer, or the play folder build of 2026-12-25 or newer. All settings named here with `-lr2...` are start switches.

27. **Smoke, dust and fire.** Shoot through a dust cloud or the smoke of a fire: a wide tunnel opens at once and closes from the rim within 3 s. Flames move smoothly, and smoke columns do not all lean the same way. (B395, B396)
28. **MK18.** The barrel is longer, and after held fire the red is seen at the hip. (B397)
29. **F = knife.** Press F in front of an enemy, standing, sprinting, in the middle of a burst and during a reload: one stab, then the gun comes back by itself, still hot. F next to an ammo box also fills up. Another key: SETTINGS, KEYBINDS, QUICK MELEE. (B401)
30. **Gun at a wall.** Walk slowly up to a wall: the gun goes across your chest, muzzle up, and you still see it. It turns further the nearer you are. Leaning on the wall you cannot fire or aim. At something low it only comes up and back, and you can fire over it. Old: `-lr2NoReadyPose` (pose), `-lr2NoWallBlock` (firing). (B403)
31. **Walking in all directions.** Strafe, walk back, turn round, start and stop: the legs and hips go the way you go and a stop ends in a step. Watch a bot do it. Old: `-lr2NoMoveFlow`. (B402)
32. **Stairs.** Walk and sprint up and down: the feet stand on the steps, step sounds keep the pace, and a kerb jolts only once. Old: `-lr2NoStairs`. (B404)
33. **Knocks.** Sprint into a wall, into a slanted wall, into another soldier, and clip a door frame with a shoulder: the body is knocked and you hear it. You do not run on the spot. Old: `-lr2NoBumps`. (B404)
34. **Eye at a wall.** Sprint straight into a wall: you never see through it. Old: `-lr2NoEyeWall`. (B409)
35. **Slide.** Sprint and press crouch (or double-tap X): no hop at the start, the view goes down and along smoothly, the gun stays in front, and you come up without the view ending in your own vest. Old: `-lr2NoSmoothSlide`. (B405)
36. **Landings.** Jump off low and high places: the legs come up in the air. A low drop bends the knees. From about 2.4 m your left hand goes to the ground, you are slow for a moment and cannot fire. Old: `-lr2NoFalls`. (B406)
37. **Roll.** Run off something 1.8 m high or more, looking the way you run, and press crouch just before you land: you roll and take no slow-down. SETTINGS, GAMEPLAY: ROLL VIEW (FULL, REDUCED, OFF) and AUTO ROLL. (B406)
38. **Sight rails.** Look at the AK-74N, FAL, SVD and MK18 up close: the rails under the sights have slots, clamps and bolts and are not flat blocks. The red dot on the SVD and MK18 sits on a riser and nothing floats. Old: `-lr2NoRailMesh`. (B407)
39. **Water on the gun.** Stand in heavy rain, or take a hit at close range: drops run along the gun, leave wet threads, hang on the lower edges and fall off. They should not cover the aiming line. Old: `-lr2NoGunRunoff`. (B408)

## Realism pass

These need the play folder build of 2026-12-26 or newer. They are not in Alpha 1.11. (B414, B415)

40. **Frame rate.** At least as smooth as the build before, on Saltworks above all. Old: `-lr2RtNear 0`.
41. **Rubble and walls.** Look at the piles and the wall tops on every map: broken concrete and brick, not boxes. Rounds stop where the pile is. Old: `-lr2NoPlaces`.
42. **Storm.** Foundry, Test Range and Deadsector in the middle of a match: dark, but you can still make out a soldier. Lamps, fires and lightning stand out. Too dark, too bright? Old: `-lr2LightOld`.
43. **End of a match.** Warm evening light, not orange all over.
44. **Guns up close.** Grain, worn edges, screws and markings on the holographic sight. The glass is violet and blue at the hip and clear when you aim. Old: `-lr2NoGunFinish`.
45. **Soldiers.** Uniforms with a visible weave, faces and gear, dark blood where a round hit. They should be as easy to see as before. Old: `-lr2NoSoldierLook`.
46. **How others move.** Rifle low when nothing is near, a visible answer to a hit, a body that collapses, the rifle back in the hands right after a stab. Old: `-lr2NoBodyLife`, `-lr2NoRealFall`.
47. **Your own view.** Steps can be felt in a walk, the gun swings in a sprint, and nothing makes you dizzy. Old: `-lr2NoGait`, `-lr2NoCarrySwing`.
48. **Grenades, tracers, holes.** The blast is dirt, dust and soot with a short flash, and it still feels strong. Every round is a tracer. Old: `-lr2OldFx`.

## Board pass

These need the play folder build with `B417` (evening of 2026-12-26 or newer).

49. **Rifle after the knife.** Press F: the rifle comes back up from below at once, with both hands on it. Old: `-lr2NoKnifeRaise`.
50. **Grip.** Fire a burst of four rounds or more without aiming: the left hand lets go a little and takes the rifle again. Old: `-lr2NoRegrip`.
51. **Over an edge.** Jump over a concrete barrier: the body leans, the knees come up and the rifle drops for a moment. The hand does not touch the edge. Old: `-lr2NoClimbBody`.
52. **Scopes at the hip.** ACOG, 1P29 and the SVD scope: dark glass, violet and blue. Aimed, nothing changes. Old: `-lr2FlatLens`.
53. **Broken walls.** Look along the wall tops, above all on Saltworks. A round can stop in the air just above a break there, because the wall it hits is still a plain box. Does that bother you? Old: `-lr2SquareBreaks`.
54. **Fire drums.** Look into one: black coals, glow between them. In a storm it lights the dry ground around it. Old: `-lr2OldDrum`, `-lr2FireGround 0`.
55. **Storm again.** Foundry is a little lighter next to walls, Deadsector has its shadows back. Old: `-lr2FoundryShadow 0 -lr2LiftEv 0.85`, `-lr2DeadOld`.
56. **Your muzzle flash under a roof.** It lights your gun and hands. Old: `-lr2ShooterGlowFloor 0`.
57. **Rain on cloth.** Tarps and flags get darker and hang heavier. Old: `-lr2NoWetCloth`.
58. **Killcam.** After a long burst the killer's barrel glows in the replay. Old: `-lr2NoKillGlow`.
59. **Full map while watching.** Press the map key as a spectator: nothing lies over the map. Old: `-lr2SpectatorOverMap`.
60. **Frame rate with ray tracing.** Saltworks, Deadsector and Foundry should run a little faster. Old: `-lr2NoRtMerge`.
61. **Turing test side by side.** It should run smoothly now, with both halves in step. Both are drawn without ray tracing, so it looks a little plainer than a match. Old: `-lr2SbsRayTracing`.

## V84

These need the play folder build V84 or newer. (B418)

62. **Killcam bullet.** Get killed by a head shot. In the slow bullet view the round is a spinning bullet with a copper jacket and, since V85, a bright streak behind it again, not a white stick.
63. **Blood.** A hit throws a short, dark red burst of mist and drops, with no flat bright disc. Stab with F or shoot from very near: the burst stays small and does not cover your view. Old: `-lr2OldBlood` (the look from before the realism pass).
64. **First tactical reload.** Start a match, fire a few rounds and press R. You must not see your own chest from above, not even for one frame.
65. **Knife from every gun.** With the MK18, an AK and the pistol, look down a little and press F. The view must not jump when the knife comes out. Old: `-lr2NoKnifeHold`.
66. **HDR colours.** On an HDR screen, sand, cloth and skin in the low sun look golden and calm, not orange or pink. Old: `-lr2HdrRichColour`.

These need the play folder build V85 or newer. (B418)

67. **Tracers and gunfire as before.** Fire long bursts by day and in a storm, and let bots shoot at you. Every round is again a long glowing streak with thin smoke behind it, and muzzle flash, hit dust, sparks and brass look as they did in the releases up to Alpha 1.11. Look of 12-26: `-lr2NewGunFx`.
68. **Your own tracers down the sight.** Aim with the holo, the red dot and the 4x and fire bursts at a target 5 m, 15 m and far away. Every round draws a bright line from the bottom of the glass up to the mark and is gone before the next one; the mark and the target stay clear. With the pistol's iron sights the slide covers the line of the first shot. Old: `-lr2NoSightTracers`.

These need the first build with the gun balance of 2027-01-01.

69. **Every gun different, every gun fair.** Play one match with each regular gun. The times to kill should feel alike, the pace, recoil and reach should not. The MK18 must feel as before. If the FAL feels weak, say so: its climb comes down first. Numbers: [TOOLING](TOOLING.md#balance-of-the-regular-guns-2027-01-01).

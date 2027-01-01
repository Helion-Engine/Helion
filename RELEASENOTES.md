# 1.2.0.0 (Pre-release)

## Features:
- Pack textures into 2D arrays for faster rendering speeds, especially on older iGPUs.
- Add chase camera and death camera.
- Add tabs to options menu and update styling.
- Update save/load menu styling to match updated options menu and include mouse scroll when changing pages.
- Add profiler view. Can be toggled in Options -> Misc -> Profiler. Individual sections can be toggled through profiler.* in the console.
- Add hud font options to switch between the loaded doom font and Helion's true type font for stats info and messages.
- Add support for new weapons and ammo for id24hacked.
- Support id24 Incerator, Calamity Blade, and fuel ammo when id24 specified from GAMECONF.
- Add binds for weapon slots 0, 8, and 9.
- Support scrolling from sky transfers.
- Support A_Jump
- Support A_StartSound
    attenuation: ATTN_NORM will use ATTN_IDLE (Doom's normal default sound attenuation behavior).
    flags: Only CHANF_DEFAULT and CHANF_LOOP supported.

## Bug Fixes:
- Fix various float checks would prevent floating enemies from floating up and/or getting stuck in ceilings when bunched together.
- Clear ambush flag in A_FaceTarget to match original behavior.
- Fix sprite rendering to use the most up to date view angle for each frame. Fixes slight stutter in sprites when rotating the view quickly.
- Add crusher compatibility for Doom maps that prevent things from being clamped to lowest floor when obstructed in x/y space. Fixes Resurgence MAP29 icon death exit.
- Fix UMAPINFO interbackdrop. Fixes A Machine That Bleeds MAP02 secret exit.
- Fix A_RadiusDamage causing monsters to target the source. Fixes New Dawn BFG.
- Fix rare case where a line segment wouldn't be considered crossed when crossing exactly on vertex.
- Fix musinfo not truncating music names to 8 characters. Fixes Abyssal Apocrypha MAP04 music changer.
- Fix boom teleport lines to use Boom's original method for non-players.
- Fix HUD drawing in letterbox areas.
- Fix HUD autoscale calculation not accounting for window resizes and tweak auto-sizing calculation.
- Fix allow item dropoff compatibility not functioning by default.
- Fix brightmap images being used in hud and endcast in place of original image.
- Update skies to render on lines that have no opening height and facing floor is greater or equal to better match original sky rendering behavior.
- Fix A_LineEffect not resetting with single activation specials. Fixes Eye Juice final boss not exiting level.
- Fix UMAPINFO intertext clear not clearing enter text of next cluster.
- Fix UMAPINFO incorrectly parsing data before a single line comment inside a multi-line comment.
- Fix pickup ammo type on custom items causing custom ammo amounts not to work.
- Use nearest black colormap index to spectre/shadow rendering in palette colormode. Fixes wads that do not use index 0 as black.
- Fix powerup items not being removed from inventory causing No switch with owned item/Allow switch with owned item not to function correctly./
- Ensure music lookups are pre-appended with D_. Fixes Doom64 for Doom 2.
- Fix issue with animated sky textures from ANIMDEFS. Fixes sky in Doom64 for Doom 2.
- Fix A_SeekTracer angles to not use movement from A_Tracer.
- Fix sky transfer not flipping sky from a save if the map wasn't loaded first.
- Fix mirror corpse with vile ghost compat not being cleared.
- Fix sector friction not being restored correctly from saves.
- Fix subsector in compatibility file for Alien Vendetta MAP01 secret and Going Down MAP21 Voodoo closet.

## Misc:
- General blockmap traversal improvements.
- Significant performance improvement for line of sight.
- Chasecam command moved to freecam.
- Minor improvement to entity ticking performance.
- Changing video color mode, software sprite clipping emulation, and true color emulate invulnerability colormap no longer requires application restart.
- Optimized shader generation for sector color and sector fog. Maps that do not use these features can see up to a 14% performance improvement on integrated GPUs.
- Write application info for GPU preference instead of relying on registry for Windows. Prevents restarts on desktops/system that don't have permissions to write the registry key.
- Moved entity id mapping to only script activators and as dictionary lookup. Helps with maps that create a lot of entities since the previous lookup would just keep expanding and removes overhead on entity creation.
- Always use framebuffer size for rendering since it can differ from the client size on certain systems.
- Make 128 sounds and same sound limit 4 defaults.
- Add killem cheat and support kill monsters in addition to killmonsters in console.
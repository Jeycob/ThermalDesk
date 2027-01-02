# Light theme, lighting studio and display gallery

Label: `ready-for-agent`

## Problem Statement

ThermalDesk only has a dark window, which is hard to read in a bright room. Lighting is a list of ports:
to see what an effect looks like, the user opens a dialog for one port, edits fields and repeats that for
every fan. Displays is a long form. It does not show what the LCD shows, layouts are picked by name only,
and the supplied layouts look plain. Trying a supplied layout can also cost the user the one they built.

## Solution

The user picks a dark, light or Windows-following window. Lighting becomes one page where every fan is
drawn with its own moving LEDs, and a click on an effect, colour or scene changes one fan or all lit fans.
Displays shows both LCDs as they look on the desk, with a gallery of drawn thumbnails, one-click use, undo
and the user's own saved layouts. New widget styles make the supplied layouts worth using as they are.
A profile saved by an older version loads, looks and behaves exactly as before.

## User Stories

### Appearance
1. As a user in a bright room, I want a light window, so that I can read it without strain.
2. As a user, I want to choose Dark, Light or Same as Windows, so that the app fits my desktop.
3. As a user, I want the change to apply at once, so that I do not restart a program that controls cooling.
4. As a user who follows Windows, I want the window to change when Windows does, so that it never stands out.
5. As an existing user, I want the window to stay dark after the update, so that nothing changes unasked.
6. As a user, I want every dialog, table, menu and graph to follow the theme, so that no part is unreadable.
7. As a user with weak eyesight, I want text to keep strong contrast in both themes, so that I can read it.
8. As an LCD owner, I want the window theme to leave my LCD colours alone, so that my layouts stay as designed.

### Lighting
9. As a user, I want to see every port's LEDs moving on one page, so that I know what is set without opening dialogs.
10. As a user, I want to click a fan and change it right there, so that editing takes seconds.
11. As a user, I want to edit all lit fans together, so that I do not repeat the same steps five times.
12. As a user, I want "all" to skip ports whose lighting I never handed over, so that other software keeps them.
13. As a user, I want to pick effects from drawn tiles, so that I recognise one before choosing it.
14. As a user, I want to pick a colour by clicking on a colour field, so that I do not type hex codes.
15. As a user, I want to type an exact hex code when I have one, so that I can match a brand colour.
16. As a user, I want quick colour swatches, so that common colours are one click.
17. As a user, I want a fan to follow the shared colour or have its own, so that I can recolour the whole PC at once.
18. As a user, I want brightness and speed sliders, so that I see the result while dragging.
19. As a user, I want to edit the colours of multi-colour effects as a strip, so that I see their order.
20. As a user, I want ready-made scenes, so that the PC looks good in one click.
21. As a user, I want a scene to keep my LED counts, names and cooling, so that it changes only the look.
22. As a user, I want undo, so that I can try things freely.
23. As a user, I want On, Off and Not controlled shown as three clear choices, so that I know who owns a port's light.
24. As a user, I want a still gradient, a running comet and a ring that fills with temperature, so that I have more than waves.
25. As a user, I want only the settings an effect uses to be active, so that I am not misled.
26. As a user, I want the page to say when the main switch, Preview or the schedule changes the real output, so that the picture does not mislead me.
27. As a user, I want the schedule to stay reachable, so that night dimming still works.
28. As a user, I want lighting edits never to touch fan speed, so that cooling stays safe.
29. As an existing user, I want my effects to look exactly as before, so that the update does not repaint my PC.

### Displays
30. As an LCD owner, I want to see both displays as they look when mounted, so that I can check them from the window.
31. As an LCD owner, I want the picture to be live, so that I see real values in the layout.
32. As an LCD owner, I want to choose a layout from thumbnails with my own readings, so that I know what I get.
33. As an LCD owner, I want a click to use a layout and one undo to take it back, so that trying is free.
34. As an LCD owner, I want my own layout kept when I try another one, so that my work is never lost, even after a restart.
35. As an LCD owner, I want to save layouts under a name and delete them, so that I can switch between them.
36. As an LCD owner, I want upright, sideways and upside-down mounting as clear choices, so that I do not think in degrees.
37. As an LCD owner, I want brightness and smoothness sliders, so that I can tune them by eye.
38. As an LCD owner, I want Widgets, Picture or video and Screen mirror as clear choices, so that I see only the fields I need.
39. As an LCD owner, I want to click a widget in the picture to edit it, so that I get straight to it.
40. As an LCD owner, I want the connection state beside the picture, so that I know whether the hardware follows.
41. As a layout author, I want to add a widget from drawn samples, so that I know what each style looks like.
42. As a layout author, I want the common properties as plain controls and the rest in a full list, so that simple edits are simple.
43. As a layout author, I want edges and centres to snap, so that layouts line up.
44. As a layout author, I want to resize from any corner, so that I do not move a widget just to grow it.
45. As a layout author, I want to switch snapping off for one drag, so that I keep pixel control.
46. As a new user, I want good layouts on both LCDs from the start, so that I need no editing.
47. As an owner of the round LCD, I want layouts made for a circle, so that nothing is cut off.
48. As an owner of the panel, I want layouts for both lying and standing mounting, so that the space is used.
49. As an LCD owner, I want unavailable readings shown calmly, so that a missing sensor does not look like a fault.
50. As an existing user, I want my layouts to render pixel for pixel as before, so that the update is safe.

## Implementation Decisions

- **Theme.** One palette of named roles with a dark and a light set of values. All window code uses roles; no
  literal colours outside the palette, except colours that are the user's own data and the LCD renderer. A
  separate role holds text on accent surfaces. Switching replaces the palette, recolours open windows in place
  and sets native scroll bars and title bars. Nothing that touches the engine is rebuilt.
- **Settings.** New optional fields only: window appearance (default dark) and saved layouts. The schema version
  stays. New enum values are added at the end. A profile without the new fields gets today's behaviour.
- **Lighting effects.** Three new effects: gradient, comet and heat ring. Existing effects keep their exact output.
  The gradient needs a palette of at least two colours, like the palette wave.
- **Scenes** live in the core library as plain data plus one function that applies a scene to a port and keeps
  everything that is not appearance. Brightness is kept as well.
- **Lighting page** edits copies of port settings and reports each edited port, the way the cooling page does. The
  main window merges lighting fields only and applies them through the existing delayed save and live update.
- "All fans" means the selected port plus every port whose light is switched on.
- **Widgets.** New styles: arc gauge, area graph, stat tile, pill bar and analog clock. They add optional widget
  fields for a caption and a second colour. Existing styles do not read them.
- **Gallery.** New layouts join the existing catalogue under new identifiers. Existing identifiers and their
  content stay. Supplied default layouts use the new styles, and a fresh installation starts with them.
- **Saved layouts** record name, canvas size, background, page rotation and widgets. They are offered only for
  the display they were made on. Using a gallery layout over an unsaved own layout first keeps it as "Previous layout".
  The number is limited so that the profile stays under its size limit.
- **Designer.** A plain inspector for common properties sits beside the full property list. Both edit the same
  working copy and share undo.

## Testing Decisions

- A good test drives the page as a user does and reads the resulting settings or picture, not private state.
- No new seams. Three existing ones are used:
  - the core test program: effects, scenes, saved-layout rules, validation, old-profile loading;
  - the app's offline check suite: pages, designer, gallery and both themes, with screenshots;
  - a round trip of a real profile copy, run locally only, because it is personal.
- Compatibility proof: layouts that use only old styles, and every old effect, give identical pixels and LED
  values before and after the change.
- Contrast of every text role on every surface is computed for both palettes.
- Prior art: the cooling page checks, the widget checks and the profile import checks.

## Out of Scope

- Detecting LED counts or device models, and lighting of devices on other controllers.
- New display hardware, and animation above the current frame-rate limits.
- Sharing layouts online.
- Any change to cooling rules.

## Further Notes

- An older version cannot open a profile that uses a new effect or widget style. Profiles that do not use them
  can still be opened by version 0.4.0.

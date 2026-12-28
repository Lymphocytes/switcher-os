# Controller layouts

Any command on any button, stick, trackpad, trigger or the gyro, for each game. It's arranged like Steam Input and does the same things, with our own look and names. It takes the place of the old Controller settings screen. Your saved profiles keep working as they did, and nothing changes until you change it.

## Where it is

Open the controller menu and choose **Controller layout**. Everything about the controller is there.

**Keep this layout for this game only** is the switch at the top:

- **Off**: what you change counts in every game without a layout of its own.
- **On**: what you change only counts in the game you're in. The first time, it starts as a copy of the layout for every game.
- Turning it off when the two layouts differ asks which one to use. The game's own layout is kept for when you turn it on again, unless you choose to use it in every game.
- The switch decides by itself. **Games use their own controller mode** under Settings is only about modes.

![The whole controller, with the switch at the top](layouts/overview.jpg)

**Settings** (the Menu button) has the rest: the controller mode, multiple players, vibration, the list of games with their own layout, the menu button, the controller itself, the layouts for the Windows desktop and for while Home is held, and Switcher OS settings.

![Settings](layouts/settings.jpg)

Pick a part to change it, or **Edit layout** for everything. **A** picks a command. The gear beside it (press Right, then A) has its settings, more commands, another name, a picture and the timing.

![The buttons](layouts/buttons.jpg)

## Change the button that opens the controller menu

**Controller layout > Settings > Menu button**, then press the button you want, or two or three together. Each kind of controller keeps its own.

- It opens on a press, on holding for half a second, or on a double press.
- Buttons the menus need themselves (A, B, X, Y, LB, RB and the D-pad) have to be held or pressed twice, or used in a pair.
- Home keeps working too, unless you turn that off. Ctrl+Alt+Home on a keyboard always works.
- The triggers can't open the menu.

![The menu button](layouts/menu-button.jpg)

## Everything in Steam's controller settings, and here

The list of items comes from the text files of Steam's own controller settings. How each was checked:

- **Tested**: a test plays made-up controller input through the real engine and looks at what comes out. A program also opened every page of the real screens and worked every row, slider, switch and choice.
- **Screen only**: the row works and is kept, but what it does goes through Windows or another program, and wasn't tried.
- **Needs a controller**: the calculation is tested, but whether it feels right, or the controller does it, can only be seen with a real one.

It has been used with a Steam Controller on one real PC. Gyro, trackpads and grips are little tested, and no other controller has been tried.

### Commands and how they're pressed

| In Steam | Here | Checked |
|---|---|---|
| Regular, double, long, start, release, chorded and soft press | The same seven, under Press | Tested. Soft press on trackpads needs a controller |
| Long press time, double tap time, soft press point and style | The same | Tested |
| Extra command, sub command, cycle commands | The same | Tested |
| Toggle, hold to repeat (turbo), repeat rate | The same | Tested |
| Fire start delay, fire end delay | Start delay, End delay, with bars under Timing | Tested |
| Interruptible, invert | The same | Tested |
| Haptics for each command | The same | Tested, strength needs a controller |
| Rename command, picture and colour in menus | The same | Tested |
| Gamepad buttons and stick directions | The same, and the PlayStation touchpad click | Tested |
| Keyboard, media and numpad keys | The same | Tested, and every key is one Windows knows |
| Mouse buttons and wheel, move to position, move by amount | The same. The position is set with sliders, not by pointing | Tested |
| Turn the camera, turn to where the stick points, level the camera | The same | Tested. Needs the dots for a full turn |
| Action set and layer commands | The same | Tested |
| Screenshot, recording, replay, magnifier, keyboard, brightness, close game, sleep, restart, shut down | The same, and ours: controller menu, Home, mode pop-up | Screen only |
| Screen reader | Windows' Narrator | Screen only |
| Light colour | The same, any colour | Tested. PlayStation controllers only, needs a controller |
| Press a button instead of picking it | Y on the command page | Tested |

### Parts of the controller

| In Steam | Here | Checked |
|---|---|---|
| D-pad, face buttons, bumpers, menu buttons, back buttons, grip sensors, always-on commands | The same | Tested. Grip sensors need a controller |
| Joystick, joystick mouse, joystick camera, mouse joystick | Joystick, Joystick mouse, Joystick camera, Mouse-like joystick | Tested |
| Flick stick with time, snap, front angle, sweep and haptics | The same | Tested |
| Joystick or trackpad to camera angles | Camera by angles | Tested |
| Mouse, mouse region | As mouse, Mouse region | Tested |
| Directional pad: 8-way, 4-way, cross gate, analog emulation | The same | Tested |
| Button pad, single button, directional swipe | The same | Tested |
| Scroll wheel: up and down, sideways, in circles, list of commands | The same, up to 10 commands | Tested |
| Radial, touch and hotbar menus | Virtual menus. Up to 20 items in a ring and 16 in the others | Tested. Showing it over a game was drawn, not tried over a real game |
| Menu size, place, opacity, labels, how an item is used, wrap, re-centre, close after use | The same. The number of items is the number you add | Tested |
| Triggers: soft and full pull, range, curve, styles, threshold | The same | Tested |
| Outer ring command, radius and invert | The same | Tested |
| Mode shifts, with one or more buttons | The same, and more than one for each part | Tested |

### Settings of sticks and trackpads

| In Steam | Here | Checked |
|---|---|---|
| Sensitivity, vertical scale, output, axis, invert, rotation | The same | Tested |
| Dead zone source, inner, outer, shape, anti-dead zone and buffer | The same | Tested |
| Response curves and custom curve, for each axis or together | The same | Tested |
| Smoothing, movement threshold, acceleration | The same | Tested, feel needs a controller |
| Trackball, friction, vertical friction, edge spin | The same | Tested, feel needs a controller |
| Trigger dampening and amount | Slower while a trigger is pulled | Tested |
| Adaptive centring, start and range | The middle is where you touch | Tested |
| Double tap time and beep, swipe duration | The same | Tested |

### Gyro

| In Steam | Here | Checked |
|---|---|---|
| To mouse, to joystick camera, to joystick deflection, D-pad, swipe, menu | The same | Tested |
| On, off or toggle with a button, any or all, tick when it turns on | The same | Tested |
| Yaw, roll, both, local, player, world, laser pointer | The same | Tested. Direction needs each kind of controller |
| Dots for a full turn, sensitivity, mixer, speed dead zone, precision speed | The same | Tested |
| Momentum and friction, lean commands | The same | Tested |
| Deflection angles, output range, power curve, lock at edges, drag centre, relative pitch and roll | The same | Tested |
| Fastest and slowest turn, angle catch-up | The same | Tested |

### Layouts, sets and layers

| In Steam | Here | Checked |
|---|---|---|
| Action sets and layers: add, copy, rename, delete | The same | Tested |
| Change set when the game shows or hides the mouse | The same | Tested against a pretend Windows |
| Templates, your layouts, export | Start from, Your layouts, and a file in Documents | Tested, file picking is screen only |
| Swap joysticks, trackpads, triggers, turn off back buttons | Quick settings | Tested |
| Desktop layout | Layout for the desktop | Tested |
| Guide button chords | While Home is held | Tested |

### The controller itself

| In Steam | Here | Checked |
|---|---|---|
| Name, test the inputs, identify | This controller | Screen only, needs a controller |
| Joystick dead zones, trackpad lock and pressure | The same | Tested, pressure needs a controller |
| Gyro calibration, and by itself | The same | Tested, needs a controller |
| Rumble, haptics, light, Nintendo button layout | The same | Tested, needs a controller |
| Turn off after a time, turn off now | The same | Tested, needs a controller |

## What Steam has and this doesn't

- **Layouts from other people, votes and official layouts.** They live on Steam's servers. Layouts go in and out as files instead.
- **A game's own named actions.** Games only give those to Steam.
- **Order of players and a different layout for each.** Layouts are for the first controller. In multiplayer the others are plain Xbox controllers, as before.
- **Steam recording markers.**
- **Steam Deck's touchscreen and virtual menus on it.** "Activate a stick or trackpad" belongs to that.
- **Pairing, controller updates and Steam's Xbox driver.** Use Steam or Windows for those.
- **The brightness of the Steam Controller's own light.**

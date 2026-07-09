Dice Widget
-----------
A tiny portable Windows desktop toy: a "Dice Box" you drag around your
screen, and dice you spawn from it - each one drops in, and you flick it
around with your mouse to roll.

------------------------------

INSTALLATION:

  - Unzip this folder.
  - Place the folder anywhere on your PC.
  - Run publish.bat once (requires the .NET 8 SDK) -> builds the app into a
    new "publish" folder containing DiceWidget.exe.
  - Double click DiceWidget.exe to start the widget.
  - DiceWidget.exe carries its own icon (the white Dice Goblin icosahedron
    on a dark badge) - that's what shows up in File Explorer and if you pin
    it to your taskbar. There's no live taskbar button while it's actually
    running though, by design (it's meant to feel like a desktop widget,
    not a normal app window).

------------------------------

HOW TO USE:

  - On launch you'll see the Dice Box - a hexagonal wooden tray with a
    carved vine-and-leaf border. When it first appears, the border traces
    itself in with a brief glow before settling into its normal look - the
    center is intentionally left open for a name/logo once we've got one.
    Drag the box anywhere like any other desktop widget - it remembers
    where you leave it (settings.json, next to the exe) and opens in the
    same spot next time. First launch (no settings file yet) centers it on
    your primary monitor.
  - Right-click the Dice Box to spawn a die: d4, d6, d8, d10, d12, d20, or
    d100. Every click spawns a BRAND NEW die - clicking d6 three times
    gives you three separate d6 on your desktop, so you can roll multiples
    (e.g. 3d6) at once.
  - Each spawned die drops from the center of the screen and settles near
    the bottom, same as before.
  - Left-click and drag a die, then let go with some speed to "flick" it -
    it bounces around the edges of whichever monitor you released it on
    (and off the Dice Box itself, and off any other dice in its way) and
    settles somewhere along the bottom, showing a freshly-rolled result.
  - Letting go WITHOUT much speed - a plain click, or just dragging a die
    somewhere and setting it down gently - does NOT reroll it. It just drops
    straight down onto the floor (or whatever's in the way) from wherever
    you released it and keeps showing whatever number it already had, same
    as picking up a physical die and setting it down elsewhere. Only an
    actual flick decides a new result.
  - Right-click a die for its style options (just "Galaxy" for now - more
    themes will show up here over time) plus "Remove," listed flat in the
    menu rather than nested in a submenu. Style is independent per die, so
    once there's more than one theme you'll be able to mix and match.
    "Remove" closes just that one die, nothing else.
  - When a die's result settles, the number briefly glows before fading
    back to normal - most visible on the Galaxy theme's gold numerals.
  - Right-click the Dice Box and choose "Exit" to close everything - the
    box and every die currently on screen.

------------------------------

v1 NOTES / KNOWN SIMPLIFICATIONS:

  - Each die type has its own flat 2D outline (triangle/square/diamond/
    kite/pentagon/hexagon per die type, loosely matching common dice-icon
    conventions), but these are still flat 2D shapes with a faked tumble
    animation, not true 3D models.
  - Each die also has its own Style, set independently per die via its
    right-click menu. Style controls the body fill, outline color, and
    text color, plus whether the number glows when it lands. Currently
    just one theme exists - Galaxy: a cloudy/nebula purple body with
    light-gold numerals and outline, inspired by translucent amethyst
    dice. It's a flat 2D approximation (a radial gradient standing in for
    the real thing's translucency/internal light), not an attempt at true
    glass/crystal rendering. More themes will get added here the same way.
  - Dice bounce off each other and off the Dice Box itself, in addition
    to the screen/monitor edges. The Box has no physics of its own though
    (no gravity, doesn't move on impact) - it's a static obstacle from the
    dice's perspective, even though you can still drag it around by hand.
    One known rough edge: since only actively-falling/rolling dice run
    collision checks each frame, dragging the Box (or another die) onto a
    die that's just sitting idle won't push that idle die out of the way -
    it'll just visually overlap until something hits it hard enough to
    wake it up.
  - d100 shows a single 1-100 numeral rather than a real two-die percentile
    readout (tens die + ones die).
  - Only the Dice Box's position persists between launches (settings.json
    next to the exe). Individual dice are not remembered - every launch
    starts fresh with just the box, no dice, no matter what was out when
    you closed it last time.
  - Any unhandled crash writes details to crash.log next to the exe (same
    pattern as the Tarkov Clock Widget) - this file only appears if
    something actually goes wrong, so its absence is normal, not evidence
    the logger is missing.
  - The result is decided the instant you flick a die (random number
    picked immediately), then the tumble/bounce animation is just visual -
    it always reveals that predetermined number once it settles. The
    bounce trajectory itself IS simple real physics (gravity + velocity +
    edge bounces), just not tied to which face lands up.
  - Physics constants (gravity, bounciness, friction, flick sensitivity)
    are starting values in DieWindow.xaml.cs, worth tuning by feel once
    it's actually running on your screen.
  - Requires Windows 10/11, x64.

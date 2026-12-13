# SoundDropper

<a href="https://macro-deck.app/store/com.labtopiafarms.sounddropper">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png">
    <img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Light.png" height="56">
  </picture>
</a>

A Linux soundboard plugin for [Macro Deck 3](https://macro-deck.app). Buttons link straight to your
own audio files, and sounds overlap instead of cutting each other off.

## Actions

| Action | What it does |
|---|---|
| **Play sound** | Plays a file once. The button can show a "playing" state while it sounds. |
| **Loop sound** | Press to start looping, press again to stop. The button can show on and off states. |
| **Stop all sounds** | Stops everything, loops included. |

Each play and loop action has its own file and volume. The file is read every time, so replacing it
on disk changes what the button plays.

## Requirements

- Linux with **PipeWire**, including `pw-link` and `pactl`
- **ffplay** (part of FFmpeg)

## Choosing where sound goes

Add the SoundDropper configuration in Macro Deck and pick an output:

- **System default**
- **A playback device**
- **A stereo pair of inputs on a running application**, such as a DAW. Start the application before
  opening the list. If it is not running when a button is pressed, the sound plays on the default
  device instead.

For application inputs, SoundDropper creates a virtual device called `SoundDropper` and connects it to
the pair you chose. The `SoundDropper` virtual device stays until PipeWire restarts.

## Making a button show that it is playing

On the button, turn on states and let the Play sound or Loop sound action provide them, then give the
`Off` and `On` states their own colour or icon.

## Building from source

```bash
dotnet test SoundDropper.slnx
dotnet tool install --global MacroDeck.Plugin.Cli --version 3.1.2
macrodeck-plugin build --source src/SoundDropper --output ./dist
```

## License

MIT, see [LICENSE](LICENSE).

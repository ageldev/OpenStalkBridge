# Contributing

Thanks for helping! OpenStalk Bridge is a hobby project, so replies can take a few days.

## You don't have to write code

- **Something doesn't work:** open an [issue](https://github.com/ageldev/OpenStalkBridge/issues/new/choose) and attach the exported logs (Log → Export logs in the app). For OMSI 2 there is a separate form that asks for the bus.
- **Ideas and questions:** use [Discussions](https://github.com/ageldev/OpenStalkBridge/discussions) or the feature request form.
- **Translations:** the app speaks 7 languages, and most of the translations were machine-assisted. If something sounds wrong, tell me the language, the sentence and how it should be. A new language is welcome too.
- **Tests:** reports such as "works on this truck / car / bus" also help.

You can write in any of the app's languages.

Please don't upload files of paid add-ons, games or other people's mods.

## Changing the code

For anything bigger than a small fix, please open an issue first, so that we don't both work on the same thing.

| Folder | What it is |
|---|---|
| `app/` | The Windows app (C#, .NET 8). The interface and all its texts are in `app/ui/index.html`. |
| `plugin/` | The ETS2 / ATS plugin (C++) |
| `plugin_omsi/` | The OMSI 2 plugin (C++, 32-bit) |
| `beamng/` | The BeamNG.drive mod (Lua) |
| `installer/` | The installer (Inno Setup) |
| `docs/` | The website |

**Building:** the easiest way is GitHub. Push to your fork with Actions switched on, and the workflow builds the installer. To build on your own PC, see the build section in the [README](https://github.com/ageldev/OpenStalkBridge/blob/main/README.md) and `build.ps1`.

**Pull requests**
- One topic per pull request.
- Say which game you tested it in. If you couldn't test it, say so, that's fine.
- New texts in the app need an entry in all languages. If you don't speak them, add the English text and mention it.

By contributing you agree that your work is published under the project's license, [GPL-3.0](https://github.com/ageldev/OpenStalkBridge/blob/main/LICENSE).

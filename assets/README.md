# Assets

There is very little here on purpose, because almost nothing the desk shows or plays is a stored file.

| What | Where it comes from | Licence |
| --- | --- | --- |
| The room, the wood, the paper, the furniture, every panel and every icon on the desk | Drawn at run time by the program's own software renderer (`src/WalnutDesk.Rendering`, `src/WalnutDesk.Components`) from code and procedural materials. No texture, model or picture file is read. | The project's (MIT) |
| The program icon `icons/WalnutDesk.ico` (ten sizes) and the tray icon | Painted by the program's own `DeskIcon` painter and written out with its own icon encoder (`tools/WalnutDesk.Preview icon`). The tray icon is painted again at run time for the size Windows asks for. | The project's (MIT) |
| Sounds | Synthesised in memory at run time (`src/WalnutDesk.Components/Audio`); no recording is used and no audio file is read or shipped. They are off by default. | The project's (MIT) |
| Fonts | **None are shipped.** Text is drawn by the program's own TrueType reader from fonts already installed on the computer (the Windows fonts folder and the person's own fonts folder) and, if present, an `assets\fonts` or `fonts` folder beside the program. A font found there keeps its own licence and is never copied anywhere by the program. | Each font's own licence (not redistributed here) |

Nothing from the upstream DEsk project — code, artwork, textures, icons, fonts or sounds — is included. See [../NOTICE.md](../NOTICE.md).

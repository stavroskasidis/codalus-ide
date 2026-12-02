# Translating Codalus IDE

Codalus IDE's text is in JSON catalogues (M23b): `src/Codalus.Shell/Localization/<locale>.json`, a flat `{ "key": "text" }` object per language. `en.json` is the source every translation follows. A string missing from a translation shows in English, so a partial translation works.

## For translators

**The languages so far**: German (`de`), Greek (`el`), French (`fr`) and Italian (`it`), first versions made by machine translation in November 2026 with a glossary of the classic IDE's terms in each language. A native speaker's corrections, however small, are welcome: a pull request that changes some strings of a file is enough.


A translation is a pull request into `develop` (D11), reviewed like any other change; native speakers reviewing one, whoever made it, are as welcome as translators:
1. Copy `en.json` to `<locale>.json`, named by its BCP 47 name: `de`, `pt-BR`, `zh-Hans`.
2. Translate the values; leave the keys.
3. Keep `{0}`-style placeholders (their order can change, their number and format can't), `$(icon)` names and underscores: the `_` before a menu's access key (`_File`, `F_ormat`) and those in names such as `JAVA_HOME`. Write a literal brace in a string with placeholders as `{{` or `}}`.
4. Write your language's own name in `language.name` (`Italiano`, `Deutsch`): the first-run setup and Options list it that way. A language is offered there only once it has one, so leave it empty until the translation is ready to use.
5. Leave a string out, or empty, to keep its English.
6. Run Codalus IDE with `--locale <locale>` to see it.

A translation that breaks these rules fails the pull request's checks (`TranslationCatalogTests`), with the key and what's wrong. In the app, a string whose placeholders don't fit shows in English rather than failing.

A regional file falls back to its language: `pt-BR`, then `pt`, then English. Right-to-left languages (Arabic, Hebrew, Persian, Urdu and others) lay the window out right to left.

Plugins carry their own translations next to their manifests (`codalus-plugin.nls.<locale>.json`, see [Plugins](plugins.md#translating-the-manifest)). The built-in plugins (AI providers, GitHub, GitLab, Azure DevOps, .NET tests) are in `src/Plugins/<plugin>/`: a language that ships translates their `codalus-plugin.nls.json` too.

## For developers

**Keys.** Where the text comes from decides its key:
- **Commands, settings, menus and tool windows** are translated as they register, by id. Their English stays in the code, and `en.json` gets it from there:
  - `command.<id>`, `category.<category>`
  - `setting.<key>.title`, `.description`, `.enum.<value>`, `settingCategory.<category>`
  - `menu.<menu or submenu location>`, `toolWindow.<id>`
  - `menuItem.<location>/<command>`: a menu entry's own title, where it isn't its command's (Solution Explorer's **Build**, File → Open → **Folder…**)
- **Views** use `{l:T <view>.<words>}` (`xmlns:l="using:Codalus.Shell.Infrastructure"`). Their English lives only in `en.json`. `python3 eng/localize-xaml.py <view.axaml>…` moves a view's literal text there.
- **Code**: `Localizer.Get("<key>", "English")` for a string, and `Localizer.Format("<key>", "English {0}", value)` for one with placeholders.

**Tests.** `LocalizationCatalogTests` keeps `en.json` equal to what the code and the views have, and stops any view gaining a hard-coded string (`tests/Codalus.Shell.Tests/localization-literals.txt`, the count left in each view, may only go down). After changing UI text, run the shell tests with `CODALUS_UPDATE_LOCALIZATION=1` to regenerate both files, and commit them.

**Translations stay complete.** The languages that ship (German, Greek, French and Italian so far) have every string of `en.json`. A change that adds UI text, or changes the English of an existing key, adds or updates that key in each translation in the same pull request, with the words each file already uses for the same terms, rather than leaving the English to show until someone notices. `TranslationCatalogTests` fails for a language that's offered (it has a `language.name`) and lacks a string of `en.json`; a translation still in progress, without its name, may have gaps. An English string rewritten under the same key isn't caught: update its translations by hand.

`TranslationCatalogTests` checks every translation against its English: the shell's `<locale>.json` against `en.json`, and each built-in plugin's `codalus-plugin.nls.<locale>.json` against its `codalus-plugin.nls.json`. A language that ships has every built-in plugin's strings as well, and what a built-in plugin's manifest shows is a `%key%` from its `nls` file (names such as GitHub, and a category that is the IDE's own, stay as written). A translation has only keys the English has, keeps each string's placeholders, `$(…)` tokens and underscores, is valid JSON without a key twice, and is named by a BCP 47 locale. When a key leaves the English, `CODALUS_UPDATE_LOCALIZATION=1` also removes it from every translation; commit those too. A translation whose English changed under the same key isn't caught here: a pull request that rewrites an English string should mention it, so the translations can follow.

**Checking.** The pseudo-languages show what isn't translatable yet:
- `codalus --locale qps-ploc` accents and lengthens every string that goes through the catalogues, so English text stands out. Clipping shows where text grows.
- `codalus --locale qps-plocm` does the same right to left.
- `--screenshot <png>` captures the window.

- **Messages built in code** (notifications, status bar messages, dialogs and their buttons, quick picks' placeholders and entries, file pickers' titles) use `Localizer.Get("msg.<file>.<words>", "English")` or `Localizer.Format(…, "English {0}", value)`. `python3 eng/localize-cs.py <file.cs>…` converts those calls' literals, and the catalogue test reads their English into `en.json`.
- **Plugins** translate their own text with `context.Localize("key", "English")`, from their `nls` files ([Plugins](plugins.md#translating-the-manifest)).

A button whose chosen text the code compares is translated once into a variable, which is both shown and compared (`var restart = Localizer.Get("msg.locale.restart", "Restart");`), never compared with its English.

- **Status and progress lines built in code** (status bar items' text, tooltips and screen reader names, progress titles and reports, the status and message lines of tool windows) do the same.

- **Labels built in code** (rows, headings, choices, tree nodes, document titles, tooltips, template and scaffolder names, save dialogs) do the same. A value the code writes or compares (an MSBuild value, a setting's value, a git verb) keeps its English and gets a separate label; code compares by an id, or by the same translated text it shows, never by English.

**Still in English**: text sent to an AI model or a tool, log lines and output, exception text, product and technology names, the command line's own messages (read before the display language loads), and a few labels that are also values: Find in Files' Look in choices, Add New Item's categories, interactive rebase's verbs. The pseudo-languages show what's left.

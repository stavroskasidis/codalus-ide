# Translating Codalus IDE

Codalus IDE's text is in JSON catalogues (M23b): `src/Codalus.Shell/Localization/<locale>.json`, a flat `{ "key": "text" }` object per language. `en.json` is the source every translation follows. A string missing from a translation shows in English, so a partial translation works.

## For translators

Translations are planned on hosted Weblate, which reads and writes these files (D11; [the project](#the-weblate-project) isn't set up there yet). Until then, a translation is a pull request:
1. Copy `en.json` to `<locale>.json`, named by its BCP 47 name: `de`, `pt-BR`, `zh-Hans`.
2. Translate the values; leave the keys.
3. Keep `{0}`-style placeholders (their order can change, their number and format can't), `$(icon)` names and underscores: the `_` before a menu's access key (`_File`, `F_ormat`) and those in names such as `JAVA_HOME`. Write a literal brace in a string with placeholders as `{{` or `}}`.
4. Write your language's own name in `language.name` (`Italiano`, `Deutsch`): the first-run setup and Options list it that way. A language is offered there only once it has one, so leave it empty until the translation is ready to use.
5. Leave a string out, or empty, to keep its English.
6. Run Codalus IDE with `--locale <locale>` to see it.

A translation that breaks these rules fails the pull request's checks (`TranslationCatalogTests`), with the key and what's wrong. In the app, a string whose placeholders don't fit shows in English rather than failing.

A regional file falls back to its language: `pt-BR`, then `pt`, then English. Right-to-left languages (Arabic, Hebrew, Persian, Urdu and others) lay the window out right to left.

Plugins carry their own translations next to their manifests (`codalus-plugin.nls.<locale>.json`, see [Plugins](plugins.md#translating-the-manifest)).

## For developers

**Keys.** Where the text comes from decides its key:
- **Commands, settings, menus and tool windows** are translated as they register, by id. Their English stays in the code, and `en.json` gets it from there:
  - `command.<id>`, `category.<category>`
  - `setting.<key>.title`, `.description`, `.enum.<value>`, `settingCategory.<category>`
  - `menu.<menu or submenu location>`, `toolWindow.<id>`
- **Views** use `{l:T <view>.<words>}` (`xmlns:l="using:Codalus.Shell.Infrastructure"`). Their English lives only in `en.json`. `python3 eng/localize-xaml.py <view.axaml>…` moves a view's literal text there.
- **Code**: `Localizer.Get("<key>", "English")` for a string, and `Localizer.Format("<key>", "English {0}", value)` for one with placeholders.

**Tests.** `LocalizationCatalogTests` keeps `en.json` equal to what the code and the views have, and stops any view gaining a hard-coded string (`tests/Codalus.Shell.Tests/localization-literals.txt`, the count left in each view, may only go down). After changing UI text, run the shell tests with `CODALUS_UPDATE_LOCALIZATION=1` to regenerate both files, and commit them.

`TranslationCatalogTests` checks every translation against its English: the shell's `<locale>.json` against `en.json`, and each built-in plugin's `codalus-plugin.nls.<locale>.json` against its `codalus-plugin.nls.json`. A translation has only keys the English has, keeps each string's placeholders, `$(…)` tokens and underscores, is valid JSON without a key twice, and is named by a BCP 47 locale. When a key leaves the English, `CODALUS_UPDATE_LOCALIZATION=1` also removes it from every translation; commit those too. A translation whose English changed under the same key isn't caught here (hosted Weblate marks those for review).

**Checking.** The pseudo-languages show what isn't translatable yet:
- `codalus --locale qps-ploc` accents and lengthens every string that goes through the catalogues, so English text stands out. Clipping shows where text grows.
- `codalus --locale qps-plocm` does the same right to left.
- `--screenshot <png>` captures the window.

- **Messages built in code** (notifications, status bar messages, dialogs) use `Localizer.Get("msg.<file>.<words>", "English")` or `Localizer.Format(…, "English {0}", value)`. `python3 eng/localize-cs.py <file.cs>…` converts those calls' literals, and the catalogue test reads their English into `en.json`.
- **Plugins** translate their own text with `context.Localize("key", "English")`, from their `nls` files ([Plugins](plugins.md#translating-the-manifest)).

**Still in English** (after M23c): text that view models build for display (labels such as "No documents open" or "0 Errors"), quick pick entries, and log lines. The pseudo-languages show them.

## The Weblate project

How the project on hosted Weblate (D11) is set up, for the maintainer. It's free on the Libre plan for public, open-source projects.

**Project**: *Codalus IDE* (`codalus-ide`), its translation instructions pointing at this page.

**Component** *IDE* (`ide`):

| Setting | Value |
|---|---|
| Source code repository | `https://github.com/codalus-dev/codalus-ide.git`, branch `develop` |
| Version control system | GitHub pull request: Weblate's own account forks the repository and opens pull requests into `develop`, which pass the same checks as any other |
| File format | JSON file (flat, not nested) |
| File mask | `src/Codalus.Shell/Localization/*.json` |
| Monolingual base language file | `src/Codalus.Shell/Localization/en.json` (not edited in Weblate: the shell tests generate it) |
| Template for new translations | empty: a new language starts as `{}` |
| Language code style | BCP, with a hyphen (`pt-BR`), as `TranslationCatalogTests` requires |
| Translation flags | `c-sharp-format`, so Weblate also checks placeholders as you type |

**Add-ons**: *Cleanup translation files* (removes the keys `en.json` no longer has, as `CODALUS_UPDATE_LOCALIZATION=1` does), *Customize JSON output* (2 spaces, Unicode kept), *Squash Git commits* (one commit per language).

**`language.name`** gets an explanation in Weblate: the language's own name (Italiano), left empty until the translation is ready to offer.

**GitHub**: a webhook on the repository, `https://hosted.weblate.org/hooks/github/`, JSON, push events, so Weblate picks up `en.json` changes as they reach `develop`. Weblate's pull requests come from a fork, so their CI runs once approved (Settings → Actions → General).


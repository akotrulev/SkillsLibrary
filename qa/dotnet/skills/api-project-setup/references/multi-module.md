# Expanding into a multi-module solution

Flat solution + shared `TestCore` + CPM make this purely additive. To add a sibling module (e.g. **api + ui**):

1. Install the sibling plugin (`qa-ui-dotnet`) and run its scaffold **inside this repo**, skipping `global.json`, `Directory.Build.props`, `.editorconfig`, `BannedSymbols.txt`, `Directory.Packages.props`, the `.slnx`, and `TestCore` — they already exist.
2. Add only the sibling's project, as its own scaffold creates it, then `dotnet sln add UiTests` and `dotnet add UiTests reference TestCore`. Its `<PackageVersion>` lines (Playwright, etc.) are added to the existing `Directory.Packages.props`. The sibling keeps its **own** `appsettings`/`allureConfig`/`Dockerfile`, so there is nothing to merge.
3. Promote anything both modules need (env config binding, the token provider, Allure setup) **up into `TestCore`**. Keep discipline-specific pieces (RestClient factory, page-object base) in their own project.
4. `dotnet test` runs every test project; `dotnet test ApiTests` runs one. Add a `.slnf` solution filter per discipline (`api.slnf`, `ui.slnf`) for focused IDE load / CI sharding instead of splitting into multiple solutions.

The same recipe folds in `AppiumTests` (Appium) and a `PerfTests` console project (NBomber — see `qa-dotnet:performance-project-setup`).

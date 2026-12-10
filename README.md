# optionality

## Run the demo

The Demo site installs itself into SQLite and creates a sample page on first run:

```sh
cd src/Umbraco.Community.Optionality/Client
npm ci && npm run build
cd ../../Umbraco.Community.Optionality.Demo
dotnet run
```

- The sample page is at http://localhost:56156/. It lists every Optionality property with its `HasValue` and value.
- The backoffice is at https://localhost:44323/umbraco. Log in as `admin@example.com` with password `1234567890`.
- To start again, stop the site and delete `src/Umbraco.Community.Optionality.Demo/umbraco/Data/Umbraco.sqlite.db*`.

The schema and sample content come from `DemoSite/DemoSiteSeeder.cs`, which only creates what's missing, so backoffice changes survive restarts.

## Building

`dotnet build` (and `dotnet pack`) also builds the backoffice client in `src/Umbraco.Community.Optionality/Client` with npm, so you need Node.js 24.13 or later (with npm 11), which the Umbraco backoffice packages need. It's skipped when nothing in the client has changed. To work on the client with `npm run watch` instead, build with `-p:OptionalityBuildClient=false`.

CI builds and tests every pull request, and pushes to `main` and `initial-build`. Pushing a `v1.2.3` tag publishes version 1.2.3 to NuGet (needs the `NUGET_API_KEY` secret).

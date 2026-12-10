# optionality

## Building

`dotnet build` (and `dotnet pack`) also builds the backoffice client in `src/Umbraco.Community.Optionality/Client` with npm, so you need Node.js 24.13 or later (with npm 11), which the Umbraco backoffice packages need. It's skipped when nothing in the client has changed. To work on the client with `npm run watch` instead, build with `-p:OptionalityBuildClient=false`.

CI builds and tests every pull request, and pushes to `main` and `initial-build`. Pushing a `v1.2.3` tag publishes version 1.2.3 to NuGet (needs the `NUGET_API_KEY` secret).

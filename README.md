# optionality

## Building

`dotnet build` (and `dotnet pack`) also builds the backoffice client in `src/Umbraco.Community.Optionality/Client` with npm, so you need Node.js 22 or later. It's skipped when nothing in the client has changed. To work on the client with `npm run watch` instead, build with `-p:OptionalityBuildClient=false`.

CI builds and tests every push and pull request. Pushing a `v1.2.3` tag publishes version 1.2.3 to NuGet (needs the `NUGET_API_KEY` secret).

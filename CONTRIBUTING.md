# Contributing

Thanks for helping! Issues and pull requests are welcome.

## Picking something up

Issues labelled `ai-contrib-welcome` are scoped so they can be done on their own, by a person or with an AI assistant. To avoid duplicated effort, say on the issue that you're working on it before you start. The roadmap is in [#16](https://github.com/glombek/optionality/issues/16).

## Getting set up

You need the .NET 10 SDK and Node.js 24.13 or later (with npm 11), which the Umbraco backoffice packages need.

```sh
cd src/Umbraco.Community.Optionality/Client
npm ci
npm run build
```

The package is `src/Umbraco.Community.Optionality`:
- `PropertyEditors/` holds the server side: the property editor, its value editor and the value converter.
- `Client/` holds the backoffice side: Lit elements built with Vite into `wwwroot/App_Plugins`, which is gitignored.

While working on the client, `npm run watch` in `Client` rebuilds on change, and `npm test` runs its tests (with [Vitest](https://vitest.dev/), in `*.test.ts` files next to the code they test).

## Trying it out

`src/Umbraco.Community.Optionality.Demo` is an Umbraco site that references the package. Run it with `dotnet run` from that folder: on first run it installs itself into SQLite and creates a sample page using Optionality properties. "Run the demo" in the README has the URLs and login.

## Before opening a pull request

- `dotnet build Umbraco.Community.Optionality.slnx` succeeds, and so do `dotnet test` and `npm test` in `Client`, with tests for what you've changed.
- If you've changed the backoffice, check it in the Demo.
- Keep stored values backwards compatible: sites may already have Optionality values saved as `{ "hasValue": …, "value": … }`.

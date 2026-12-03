# Contributing

Thanks for helping! Issues and pull requests are welcome.

## Picking something up

Issues labelled `ai-contrib-welcome` are scoped so they can be done on their own, by a person or with an AI assistant. To avoid duplicated effort, say on the issue that you're working on it before you start. The roadmap is in [#16](https://github.com/glombek/optionality/issues/16).

## Getting set up

You need the .NET 10 SDK and Node.js 22 or later.

```sh
cd src/Umbraco.Community.Optionality/Client
npm ci
npm run build
```

The package is `src/Umbraco.Community.Optionality`:
- `PropertyEditors/` holds the server side: the property editor, its value editor and the value converter.
- `Client/` holds the backoffice side: Lit elements built with Vite into `wwwroot/App_Plugins`, which is gitignored.

While working on the client, `npm run watch` in `Client` rebuilds on change.

## Trying it out

`src/Umbraco.Community.Optionality.Demo` is an Umbraco site that references the package. Run it with `dotnet run` from that folder. See the README for what it sets up.

## Before opening a pull request

- `dotnet build Umbraco.Community.Optionality.slnx` and the tests (`dotnet test`) pass.
- If you've changed the backoffice, check it in the Demo.
- Keep stored values backwards compatible: sites may already have Optionality values saved as `{ "hasValue": …, "value": … }`.

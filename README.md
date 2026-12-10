# Optionality

Makes any Umbraco property **explicitly optional** by wrapping another Data Type. Editors turn **Has value** on or off in front of the usual editor, so your code can tell "not set" apart from a value that's empty, zero or false.

![Optionality properties in the backoffice: a "Has value" toggle in front of each wrapped editor](https://raw.githubusercontent.com/glombek/optionality/main/docs/images/backoffice.png)

## Why

- **Nullable booleans:** a toggle can't tell "no" from "not answered". Wrapped in Optionality, it can: `Has value` off, or on with true/false.
- **Empty vs not set:** an intentionally blank subtitle is different from one nobody filled in.
- **Overrides:** "use this title instead of the page name", where an empty override is still an override.

In Razor, an Optionality property is an `Optional<T>`, where `T` is whatever the wrapped Data Type returns, with `HasValue` and `Value`.

## Install

It's a pre-release, so include pre-releases when you install it:

```sh
dotnet add package Umbraco.Community.Optionality --prerelease
```

It supports Umbraco 18.

## Set up

1. In **Settings → Data Types**, create a Data Type and choose the **Optionality** property editor.
2. Under **Data Type**, pick the existing Data Type to make optional (e.g. *Textstring* or *True/false*).
3. Use the new Data Type on your Document Types like any other.

The value is stored as `{ "hasValue": true, "value": … }`, where `value` is the wrapped Data Type's own value. When "Has value" is turned off, the value is kept, so turning it back on restores it, but it isn't output.

## Limitations

This package is pre-release. Known gaps are tracked in the [roadmap](https://github.com/glombek/optionality/issues/16), including complex editors such as blocks and rich text ([#3](https://github.com/glombek/optionality/issues/3)).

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

## Contributing

See [CONTRIBUTING.md](https://github.com/glombek/optionality/blob/main/CONTRIBUTING.md).

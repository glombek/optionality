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

## Content Delivery API

Optionality properties come out of the Content Delivery API as an object, so a headless client can tell "not set" from an empty value:

```json
"subtitle": { "hasValue": true, "value": "" },
"isFeatured": { "hasValue": false, "value": null },
"relatedLinks": { "hasValue": true, "value": [ { "url": "https://umbraco.com", "title": "Umbraco", "linkType": "External", … } ] }
```

- `value` is exactly what the wrapped Data Type would return on its own, including expanded pickers and blocks (`expand`/`fields` work as usual).
- An unset value's kept draft isn't exposed (`"value": null`).
- A property that has never been saved has no value at all, so it comes out as plain `null`, as for any other property.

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

A second page, **Variant demo**, adds a Danish language and culture-variant Optionality properties. Its page shows each property's value per culture.

The schema and sample content come from `DemoSite/DemoSiteSeeder.cs`, which only creates what's missing, so backoffice changes survive restarts.

## Using `Optional<T>` in Razor

An Optionality property returns `Optional<T>`, where `T` is whatever the wrapped Data Type returns, e.g. `Optional<string>` for a Textstring or `Optional<IPublishedContent>` for a Content Picker. Models Builder generates these types for you.

```cshtml
@* An override: a set value wins, even if it's empty; otherwise fall back. *@
<h1>@(Model.TitleOverride.HasValue ? Model.TitleOverride.Value : Model.Name)</h1>
<h1>@Model.TitleOverride.GetValueOrDefault(Model.Name)</h1>

@if (Model.IsFeatured.TryGetValue(out bool featured)) { … }   @* answered yes or no, rather than left unset *@

@Model.Subtitle                                                 @* writes nothing when not set *@
@(Model.Price.Map(p => p.ToString("C")))                       @* transforms a set value, keeping "not set" *@

@* Without Models Builder *@
@(Model.Value<Optional<string>>("titleOverride").GetValueOrDefault(Model.Name))
```

Converting an `Optional<T>` to `T` has to be done explicitly (`(string?)Model.TitleOverride`), so "not set" can't silently turn into a default value.

## Variants

Optionality properties can vary by culture. "Has value" and the value are both stored per culture, and a shared (invariant) property is the same in every culture. Properties that share one Optionality Data Type can vary differently from each other. Segments haven't been tried yet, nor have block editors with variant element types inside Optionality (see #20).

## Switching an existing property to Optionality

You can change an existing property's Data Type to an Optionality Data Type wrapping the one it used before. Values saved before the switch aren't in Optionality's `{ "hasValue": …, "value": … }` format. They're read as **set**, with the value as it was, unless they're empty (null or blank text), in which case they're read as not set. This applies on the front end and in the backoffice. Umbraco doesn't change stored values when a property's Data Type changes (a Numeric's number stays a number, for example), and each value is stored in Optionality's format the next time the page is saved in the backoffice, so there's nothing to migrate. Saving from code with `IContentService` keeps the value as it is, which is still read the same way.

## Changing the wrapped Data Type

You can change which Data Type an Optionality Data Type wraps, or change the wrapped Data Type itself, at any time. It takes effect straight away, without a restart, including the `Optional<T>` type Razor sees. With Models Builder's `InMemoryAuto` mode the generated models update too; with `SourceCodeAuto` or `SourceCodeManual`, regenerate the models (and rebuild) to pick up a new `Optional<T>` type.

Existing values are kept as they were saved:
- If a saved value can't be read by the new wrapped Data Type (e.g. text saved under a Textstring, now wrapped as a Numeric), the property still reports that it has a value, but with the new type's default value. The failure is logged as a warning.
- If the wrapped Data Type is deleted, the property reads as `Optional<object>` with no value. In the backoffice, the property says the wrapped Data Type no longer exists, and the saved value is kept until another Data Type is picked.

## Building

`dotnet build` (and `dotnet pack`) also builds the backoffice client in `src/Umbraco.Community.Optionality/Client` with npm, so you need Node.js 24.13 or later (with npm 11), which the Umbraco backoffice packages need. It's skipped when nothing in the client has changed. To work on the client with `npm run watch` instead, build with `-p:OptionalityBuildClient=false`.

CI builds and tests every pull request, and pushes to `main` and `initial-build`. Pushing a `v1.2.3` tag publishes version 1.2.3 to NuGet (needs the `NUGET_API_KEY` secret).

## Contributing

See [CONTRIBUTING.md](https://github.com/glombek/optionality/blob/main/CONTRIBUTING.md).

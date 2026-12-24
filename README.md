# Optionality

Makes any Umbraco property **explicitly optional** by wrapping another Data Type. Editors turn **Has value** on or off in front of the usual editor, so your code can tell "not set" apart from a value that's empty, zero or false.

![Optionality properties in the backoffice: a "Has value" toggle in front of each wrapped editor](https://raw.githubusercontent.com/glombek/optionality/main/docs/images/backoffice.png)

## Why

- **Nullable booleans:** a toggle can't tell "no" from "not answered". Wrapped in Optionality, it can: `Has value` off, or on with true/false.
- **Empty vs not set:** an intentionally blank subtitle is different from one nobody filled in.
- **Overrides:** "use this title instead of the page name", where an empty override is still an override.

In Razor, an Optionality property is `null` when it isn't set, so `??` falls back to something else. See [Using the values in Razor](#using-the-values-in-razor).

## Install

```sh
dotnet add package Umbraco.Community.Optionality
```

It supports Umbraco 18.

## Set up

1. In **Settings → Data Types**, create a Data Type and choose the **Optionality** property editor.
2. Under **Data Type**, pick the existing Data Type to make optional (e.g. *Textstring* or *True/false*).
3. Use the new Data Type on your Document Types like any other.

The value is stored as `{ "hasValue": true, "value": … }`, where `value` is the wrapped Data Type's own value. When "Has value" is turned off, the value is kept, so turning it back on restores it, but it isn't output.

## Using the values in Razor

An Optionality property is `null` when "Has value" is off. When it's on, it's the wrapped Data Type's value. "Set to nothing" is what the wrapped Data Type gives when it's empty, as a plain property of it would, and that decides the property's type:

| When it's empty, the wrapped Data Type gives | Property type | Not set | Set to nothing |
|---|---|---|---|
| A value: `""` (text, Dropdown), `0`, `false`, an empty list (multiple pickers, Multi URL Picker, Checkbox list, Tags), `BlockListModel.Empty`, `BlockGridModel.Empty`, empty rich text | the wrapped type, made nullable (`string?`, `int?`, `bool?`, …) | `null` | that value |
| `null`, for a number, `bool` or other value type | the wrapped type, made nullable | `null` | its default (`0`, `false`), which is what a plain property reads |
| `null`, for an array, `List<T>`, or an interface an array implements (`IEnumerable<T>`, `IReadOnlyList<T>`, …) | the wrapped type | `null` | an empty list |
| `null`, for anything else: single pickers (`IPublishedContent`, `MediaWithCrops`), a Multi URL Picker limited to one `Link`, Image Cropper, Color Picker, Radiobox | `Optional<T>` | `null` | an `Optional<T>` whose `Value` is `null` |
| Dates and times (`DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`) | `Optional<T>` | `null` | an `Optional<T>` holding the Data Type's own value, e.g. `DateTime.MinValue` |

Optionality asks each wrapped Data Type's converter what it gives for no value, so other packages' Data Types follow the same rule. When that's `null`, `null` would mean both "not set" and "set to nothing" (e.g. a Content Picker that's on, with nothing picked), so the property is an `Optional<T>` instead: `null` when not set, and an `Optional<T>` holding the value (maybe `null`) when set. Dates and times are `Optional<T>` too, because the minimum date or zero time they give when empty looks like a real value. Which type a property has depends on the wrapped Data Type's settings: a Multi URL Picker limited to one link is a `Link`, not a list.

```cshtml
@* An override: a set value wins, even if it's empty; otherwise fall back. *@
<h1>@(Model.TitleOverride ?? Model.Name)</h1>

@if (Model.IsFeatured is bool featured) { … }   @* answered yes or no, rather than left unset *@

@Model.Subtitle                                 @* writes nothing when not set *@

@* Optional<T> converts to T, so ?? works for it too: *@
<a href="@((Model.LinkOverride ?? Model.Link)?.Url)">…</a>   @* not set → Link; set to nothing → null *@

@* Without Models Builder *@
@(Model.Value<string>("titleOverride") ?? Model.Name)
```

**Interfaces:** C# never applies a conversion to or from an interface, so `??` doesn't compile (`CS0019`) when the type or the fallback is an interface, such as `IPublishedContent`, `IPublishedElement` or a Models Builder composition. Use one of these instead:

```cshtml
@((Model.PageOverride is { } o ? o.Value : Model.Page)?.Name)   @* keeps "set to nothing" *@
@((Model.PageOverride?.Value ?? Model.Page)?.Name)              @* "set to nothing" falls back too *@
```

**Pickers:** a single Media Picker is an `Optional<MediaWithCrops>` and a Single Link an `Optional<Link>`, so `??` works for them: `(Model.HeroOverride ?? Model.Hero)?.Url()`. Multiple Media Pickers, Multi URL Pickers and Multinode Treepickers are lists (`IEnumerable<MediaWithCrops>?`, `IEnumerable<Link>?`, `IEnumerable<IPublishedContent>?`), which are empty when set to nothing. A Multinode Treepicker limited to one item is an `Optional<IPublishedContent>`, so it needs `is { } o ? o.Value : …` as above. A picker's references (such as "Used by" on a picked media item) are only tracked while "Has value" is on.

**Careful:** the conversion also lets `Link? link = Model.LinkOverride;` compile, which turns "not set" into `null`, the same as "set to nothing". Keep the `Optional<Link>` if you need the difference.

`Optional<T>` has `Value`, equality and `ToString()`, and nothing else. `@Model.LinkOverride` writes what the value would on its own: HTML such as rich text as it is, and anything else encoded.

**Block List, Block Grid and Single Block:** a Block List is a `BlockListModel?` and a Block Grid a `BlockGridModel?`, which are `BlockListModel.Empty` and `BlockGridModel.Empty` when set to nothing. A Single Block has no empty value, so it's an `Optional<BlockListItem>`, whose `Value` is `null` when set to nothing. Each block is its element type's Models Builder model, as unwrapped (e.g. a `BlockListItem<Quote>`), and Umbraco's helpers render them with your partial views as usual, a Block Grid with its areas:

```cshtml
@await Html.GetBlockListHtmlAsync(Model.Sections ?? Model.DefaultSections)  @* not set → the default; set to nothing → nothing *@
@await Html.GetBlockGridHtmlAsync(Model.Grid)                               @* writes nothing when not set or set to nothing *@
@if (Model.Hero is { } hero) { @await Html.GetBlockHtmlAsync(hero.Value) }  @* a Single Block: writes nothing when set to nothing *@
```

**Rich text** is an `IHtmlEncodedString?`, which is empty when set to nothing, so `@(Model.BannerOverride ?? Model.Banner)` writes the override's HTML even when it's empty. Blocks in it are rendered with their partial views in `Views/Partials/richtext/Components/`, as they are unwrapped.

**Tags, Dropdowns and lists:** Tags, a Checkbox list and a multiple Dropdown are `IEnumerable<string>?`, which are empty when set to nothing, so `Model.Tags ?? ["house blend"]` falls back only when not set. A single Dropdown is a `string?`, which is `""` when set to nothing. A Radiobox is an `Optional<string>`, as a plain one is `null` with nothing selected (once an option is picked, the editor can't clear it, as unwrapped). A wrapped Tags editor uses its own Data Type's tag group and storage type, and the page's tags are only in Umbraco's tag store (`ITagQuery`, and the backoffice's tag suggestions) while "Has value" is on.

### Always return `Optional<T>`

To make every Optionality property an `Optional<T>`, value types included, for one convention across your code:

```json
"Optionality": { "AlwaysReturnOptional": true }
```

It's read at startup, so restart the site, and regenerate your models, after changing it. In the Content Delivery API, it wraps every value that's set in a `{ "hasValue": true, "value": … }` object.

### Overriding empty values

If a Data Type's converter gives an empty value that could be mistaken for a real one, as dates do, or gives `null` where you have a better empty value, register an `IOptionalityEmptyValueProvider`. It can match the type, or the wrapped property type's editor or Data Type, and answers `true` (here's the empty value: `T?`), `false` (there's none: `Optional<T>`) or `null` (leave it to the converter):

```csharp
public class MyEmptyValues : IOptionalityEmptyValueProvider
{
    public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) =>
        type == typeof(MyListModel) ? true
        : wrapped.EditorAlias == "My.StarRating" ? false
        : null;

    public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) => MyListModel.Empty;
}

public class MyComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) =>
        builder.OptionalityEmptyValueProviders().Append<MyEmptyValues>();
}
```

### What Optionality doesn't change

Optionality never changes the type or the values a wrapped Data Type returns. It only adds "not set", by making the type nullable or wrapping it in an `Optional<T>`. "Set to nothing" is whatever the wrapped Data Type gives when it's empty, as a plain property of that Data Type would: a Dropdown with nothing selected is `""`, and a Radiobox is `null`. The one exception is lists: where a Data Type gives `null` for an empty list, Optionality gives an empty list, which can't be mistaken for a real one, so the property can be nullable rather than an `Optional<T>`.

To change what a Data Type itself returns, such as an empty Numeric being `null` rather than `0`, use a package that replaces its value converter, such as [Emptiness](https://github.com/JasonElkin/Emptiness). Optionality reads the wrapped value with whichever converter Umbraco picks, so it uses theirs.

## Content Delivery API

The Content Delivery API follows the same rule as Razor (see the table in [Using the values in Razor](#using-the-values-in-razor)), with the wrapped Data Type's Delivery API values. A property that isn't set is `null`. When it's set, it's the wrapped Data Type's own value, and set to nothing is what it gives in the Delivery API when it's empty (e.g. `""`, `[]`, `{ "markup": "", "blocks": [] }`, `{ "items": [] }` for a Block List, `false` or `0`). Where that's `null`, as for a single Content Picker, or it's a date, the value is wrapped in an object instead, as Razor wraps it in an `Optional<T>`. The Delivery API gives some Data Types a different type from Razor: Media Pickers and Multi URL Pickers are always lists, so even a single one is `[]` when set to nothing.

```json
"subtitle": "",
"isFeatured": null,
"relatedLinks": [ { "url": "https://umbraco.com", "title": "Umbraco", "linkType": "External", … } ],
"heroOverride": { "hasValue": true, "value": null },
"sections": { "items": [ { "content": { "contentType": "quote", "id": "…", "properties": { … } }, "settings": null } ] },
"hero": { "hasValue": true, "value": { "content": { "contentType": "quote", … }, "settings": null } },
"pageOverride": { "hasValue": true, "value": { "name": "About us", "contentType": "page", … } }
```

- `value` is exactly what the wrapped Data Type would return on its own, including expanded pickers and blocks (`expand`/`fields` work as usual).
- An unset value's kept draft isn't exposed.
- Each property's type in the Delivery API's OpenAPI document shows which shape it has.
- With `Optionality:AlwaysReturnOptional` on, every value that's set is wrapped in the object.

## Variants

Optionality properties can vary by culture. "Has value" and the value are both stored per culture, and a shared (invariant) property is the same in every culture. Properties that share one Optionality Data Type can vary differently from each other. Segments haven't been tried yet, nor have block editors with culture-variant element types inside Optionality (see #4).

## Switching an existing property to Optionality

You can change an existing property's Data Type to an Optionality Data Type wrapping the one it used before. Values saved before the switch aren't in Optionality's `{ "hasValue": …, "value": … }` format. They're read as **set**, with the value as it was, unless they're empty (null or blank text), in which case they're read as not set. This applies on the front end and in the backoffice. Umbraco doesn't change stored values when a property's Data Type changes (a Numeric's number stays a number, for example), and each value is stored in Optionality's format the next time the page is saved in the backoffice, so there's nothing to migrate. Saving from code with `IContentService` keeps the value as it is, which is still read the same way.

## Changing the wrapped Data Type

You can change which Data Type an Optionality Data Type wraps, or change the wrapped Data Type itself, at any time. It takes effect straight away, without a restart, including the property's type in Razor. A new wrapped type can switch a property between `T?` and `Optional<T>` (see [Using the values in Razor](#using-the-values-in-razor)). With Models Builder's `InMemoryAuto` mode the generated models update too; with `SourceCodeAuto` or `SourceCodeManual`, regenerate the models (and rebuild) to pick up the new type.

Existing values are kept as they were saved:
- If a saved value can't be read by the new wrapped Data Type (e.g. text saved under a Textstring, now wrapped as a Numeric), the property is still set, but to nothing: the type's empty value (e.g. `""` or an empty list), or an `Optional<T>` whose `Value` is `null`. The failure is logged as a warning. In the backoffice, the wrapped editor is empty if the value doesn't fit how the new Data Type stores values, and saving the page replaces the old value.
- If the wrapped Data Type is deleted, the property is an `Optional<object>` and reads as not set (`null`). In the backoffice, the property says the wrapped Data Type no longer exists, and the saved value is kept until another Data Type is picked.

## Limitations

- **Block List, Block Grid and Single Block** work in the backoffice: adding blocks, copying and pasting them (including a block that holds a wrapped block editor), sort mode, dragging blocks to a new order, and validation errors on the fields inside blocks. On the front end, their blocks come out of the published cache as their element types' Models Builder models and render with their partial views, a Block Grid with its areas, and in the Delivery API a Block List or Block Grid is its usual `{ "items": … }` object, while a Single Block, which has no empty value, is wrapped in `{ "hasValue": true, "value": … }` (see [Using the values in Razor](#using-the-values-in-razor) and [Content Delivery API](#content-delivery-api)); the Demo's blocks pages show each of them set, set to nothing and not set. Two gaps remain:
  - Block editors with culture-variant element types haven't been tested yet ([#4](https://github.com/glombek/optionality/issues/4)).
  - Duplicating a page keeps a wrapped block editor's block keys, where Umbraco gives an unwrapped one's blocks new keys.
- **Rich text** works, including blocks in it: inserting and editing blocks from the toolbar, and validation errors on the blocks' fields. Its blocks render with their partial views in `Views/Partials/richtext/Components/`, as unwrapped, and come out as `{ "markup": …, "blocks": [ … ] }` in the Delivery API. Copying a block that holds wrapped rich text should give the rich text's blocks new keys, as unwrapped: that's tested against Umbraco's own code, but hasn't been tried in the backoffice. Duplicating a page keeps the wrapped rich text's block keys, as it does for wrapped block editors.
- **Segments** haven't been tested ([#4](https://github.com/glombek/optionality/issues/4)).

The [roadmap](https://github.com/glombek/optionality/issues/16) tracks what's planned.

## Run the demo

The Demo site installs itself into SQLite and creates a sample page on first run:

```sh
cd src/Umbraco.Community.Optionality/Client
npm ci && npm run build
cd ../../Umbraco.Community.Optionality.Demo
dotnet run
```

- The sample page is at http://localhost:56156/. It lists every Optionality property with its type, whether it's set, and its value. It includes the pickers: a Media Picker (holding one of two small images the demo adds to the media library) and a Multiple Media Picker (holding both), a Multi URL Picker, a Single Link (a Multi URL Picker limited to one link), a Multinode Treepicker, and a Single Node Treepicker (a Multinode Treepicker limited to one item).
- The backoffice is at https://localhost:44323/umbraco. Log in as `admin@example.com` with password `1234567890`.
- To start again, stop the site and delete `src/Umbraco.Community.Optionality.Demo/umbraco/Data/Umbraco.sqlite.db*`.

The sample page's **Tags and lists** group has Tags, a Dropdown, a multiple Dropdown, a Checkbox list and a Radiobox, with coffee options and their own tag group, from `DemoSite/ListEditorsDemoSeeder.cs`. The page also lists the tags Umbraco has recorded for the group.

**Blocks demo**, under the sample page, wraps a Block List with two block types, a Block List with inline editing, a Block Grid and a Single Block, with an unwrapped Block List to compare, and an unwrapped Block List whose block holds a wrapped Block List. It also has Rich Text with blocks, whose toolbar inserts a callout block. On a database created before this was added to the demo, it's added on the next start, with a callout in it, and the page is republished if it had no unpublished changes. Its quote blocks have a mandatory field, and an author that must start with a capital letter, and the callout's heading is mandatory, to try validation. The page renders each block editor with its partial views in `Views/Partials/blocklist`, `blockgrid` and `singleblock`, from the Models Builder model, and the Block Grid has a section block with an area. Two more pages, **Blocks demo: set to nothing** and **Blocks demo: not set**, have every wrapped editor in that state. On a database created before these were added, they're added on the next start, and a section is added at the top of the first page's grid, keeping the blocks already in it. That's skipped, and logged, if the grid's "Has value" is off, it's set to nothing, or the page has unpublished changes.

A second page, **Variant demo**, adds a Danish language and culture-variant Optionality properties. Its page shows each property's value per culture.

**Harbour Coffee** is a small example site. Its home page holds the site's settings (a title suffix, an announcement banner, a header button and a delivery charge), and each page can override them with Optionality properties. The overrides that need Optionality are the empty ones: the order page turns off the banner and the header button, the subscription page makes delivery free with a charge of 0, and a campaign page drops the title suffix. Each page shows how its settings were worked out.

The schema and sample content come from `DemoSite/DemoSiteSeeder.cs`, which only creates what's missing, so backoffice changes survive restarts. On an existing database it also adds demo properties added since (so a demo property deleted from the Document Type comes back on restart) and fills in pickers that have never had a value; the page is only republished if it had no unpublished changes.

The pages use Models Builder models, in `SourceCodeAuto` mode: they're written to `src/Umbraco.Community.Optionality.Demo/umbraco/models` when a Document Type changes, and committed, so rebuild after changing the schema.

## Building

`dotnet build` (and `dotnet pack`) also builds the backoffice client in `src/Umbraco.Community.Optionality/Client` with npm, so you need Node.js 24.13 or later (with npm 11), which the Umbraco backoffice packages need. It's skipped when nothing in the client has changed. To work on the client with `npm run watch` instead, build with `-p:OptionalityBuildClient=false`.

CI builds and tests every pull request, and pushes to `main` and `initial-build`. Pushing a `v1.2.3` tag publishes version 1.2.3 to NuGet with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), which needs a policy on nuget.org and the `NUGET_USER` secret.

## Contributing

See [CONTRIBUTING.md](https://github.com/glombek/optionality/blob/main/CONTRIBUTING.md).

## Licence

[MIT](https://github.com/glombek/optionality/blob/main/LICENSE)

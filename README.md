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

## Switching an existing property to Optionality

You can change an existing property's Data Type to an Optionality Data Type wrapping the one it used before. Values saved before the switch aren't in Optionality's `{ "hasValue": …, "value": … }` format. They're read as **set**, with the value as it was, unless they're empty (null or blank text), in which case they're read as not set. This applies on the front end and in the backoffice. Umbraco doesn't change stored values when a property's Data Type changes (a Numeric's number stays a number, for example), and each value is stored in Optionality's format the next time the page is saved in the backoffice, so there's nothing to migrate. Saving from code with `IContentService` keeps the value as it is, which is still read the same way.

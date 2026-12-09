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

A second page, **Variant demo**, adds a Danish language and culture-variant Optionality properties. Its page shows each property's value per culture.

The schema and sample content come from `DemoSite/DemoSiteSeeder.cs`, which only creates what's missing, so backoffice changes survive restarts.

## Variants

Optionality properties can vary by culture. "Has value" and the value are both stored per culture, and a shared (invariant) property is the same in every culture. Properties that share one Optionality Data Type can vary differently from each other. Segments haven't been tried yet, nor have block editors with variant element types inside Optionality (see #20).

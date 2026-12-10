# optionality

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

The schema and sample content come from `DemoSite/DemoSiteSeeder.cs`, which only creates what's missing, so backoffice changes survive restarts.

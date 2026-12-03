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

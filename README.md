# optionality

## Changing the wrapped Data Type

You can change which Data Type an Optionality Data Type wraps, or change the wrapped Data Type itself, at any time. It takes effect straight away, without a restart, including the `Optional<T>` type Razor sees. With Models Builder's `InMemoryAuto` mode the generated models update too; with `SourceCodeAuto` or `SourceCodeManual`, regenerate the models (and rebuild) to pick up a new `Optional<T>` type.

Existing values are kept as they were saved:
- If a saved value can't be read by the new wrapped Data Type (e.g. text saved under a Textstring, now wrapped as a Numeric), the property still reports that it has a value, but with the new type's default value. The failure is logged as a warning.
- If the wrapped Data Type is deleted, the property reads as `Optional<object>` with no value. In the backoffice, the property says the wrapped Data Type no longer exists, and the saved value is kept until another Data Type is picked.

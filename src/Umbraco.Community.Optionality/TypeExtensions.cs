namespace Umbraco.Community.Optionality;

internal static class TypeExtensions
{
    /// <summary>
    /// <c>T</c> for a <c>Nullable&lt;T&gt;</c>, otherwise <c>null</c>. On .NET 11, <see cref="Nullable.GetUnderlyingType"/>
    /// throws for Models Builder's placeholder types, which stand in for models before they're compiled.
    /// </summary>
    public static Type? NullableUnderlyingType(this Type type) =>
        type.IsGenericType && !type.IsGenericTypeDefinition && type.GetGenericTypeDefinition() == typeof(Nullable<>)
            ? type.GetGenericArguments()[0]
            : null;
}

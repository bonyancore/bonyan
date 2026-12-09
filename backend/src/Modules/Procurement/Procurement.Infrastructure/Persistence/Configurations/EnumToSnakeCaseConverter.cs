using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

internal sealed class EnumToSnakeCaseConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumStorageName.ToSnakeCase(value.ToString()),
    value => EnumStorageName.FromSnakeCase<TEnum>(value))
    where TEnum : struct, Enum;

internal sealed class NullableEnumToSnakeCaseConverter<TEnum>() : ValueConverter<TEnum?, string?>(
    value => value.HasValue ? EnumStorageName.ToSnakeCase(value.Value.ToString()) : null,
    value => value == null ? null : EnumStorageName.FromSnakeCase<TEnum>(value))
    where TEnum : struct, Enum;

internal static class EnumStorageName
{
    public static string ToSnakeCase(string name) =>
        Regex.Replace(name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

    public static TEnum FromSnakeCase<TEnum>(string value)
        where TEnum : struct, Enum
    {
        var name = Regex.Replace(value, "_([a-z])", match => match.Groups[1].Value.ToUpperInvariant());
        return Enum.Parse<TEnum>(name, ignoreCase: true);
    }
}

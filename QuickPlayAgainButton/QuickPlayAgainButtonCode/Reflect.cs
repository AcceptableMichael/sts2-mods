using System.Reflection;

namespace QuickPlayAgainButton.QuickPlayAgainButtonCode;

/// <summary>Access to the game's private fields, including ones declared on base classes.</summary>
internal static class Reflect
{
    public static T? Get<T>(object target, string fieldName)
    {
        return FindField(target.GetType(), fieldName)?.GetValue(target) is T value ? value : default;
    }

    public static void Set(object target, string fieldName, object? value)
    {
        FindField(target.GetType(), fieldName)?.SetValue(target, value);
    }

    private static FieldInfo? FindField(Type? type, string fieldName)
    {
        while (type != null)
        {
            var field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field != null)
            {
                return field;
            }

            type = type.BaseType;
        }

        return null;
    }
}

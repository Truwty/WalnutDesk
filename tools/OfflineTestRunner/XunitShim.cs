// A small stand-in for the parts of xUnit that the tests in this repository use. It exists only so the tests can be compiled and run on a machine that cannot
// download NuGet packages (as the one this code was written on). The tests themselves are written against the real xUnit API (see tests/*/*.csproj), and
// `dotnet test` with the real packages is the way to run them everywhere else. Nothing here ships with the program.
using System.Collections;

namespace Xunit;

[AttributeUsage(AttributeTargets.Method)]
public class FactAttribute : Attribute
{
    public string? Skip { get; set; }
    public string? DisplayName { get; set; }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class TheoryAttribute : FactAttribute { }

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class InlineDataAttribute : Attribute
{
    public InlineDataAttribute(params object?[]? data) => Data = data ?? new object?[] { null };   // [InlineData(null)] means one null argument
    public object?[] Data { get; }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class TraitAttribute : Attribute
{
    public TraitAttribute(string name, string value) { Name = name; Value = value; }
    public string Name { get; }
    public string Value { get; }
}

public class XunitException : Exception
{
    public XunitException(string message) : base(message) { }
}

public static class Assert
{
    private static void Fail(string message) => throw new XunitException(message);

    private static string Show(object? o) => o switch
    {
        null => "null",
        string s => "\"" + s + "\"",
        IEnumerable e and not string => "[" + string.Join(", ", e.Cast<object?>().Take(20).Select(Show)) + "]",
        _ => o.ToString() ?? "?",
    };

    public static void True(bool condition, string? userMessage = null) { if (!condition) Fail(userMessage ?? "Expected: True, Actual: False"); }
    public static void False(bool condition, string? userMessage = null) { if (condition) Fail(userMessage ?? "Expected: False, Actual: True"); }
    public static void Null(object? o) { if (o is not null) Fail("Expected: null, Actual: " + Show(o)); }
    public static void NotNull(object? o) { if (o is null) Fail("Expected: not null"); }

    public static void Equal<T>(T expected, T actual)
    {
        if (expected is IEnumerable ea && actual is IEnumerable aa && expected is not string)
        {
            var e = ea.Cast<object?>().ToList();
            var a = aa.Cast<object?>().ToList();
            if (e.Count != a.Count || !e.Zip(a).All(p => Equals(p.First, p.Second))) Fail($"Expected: {Show(expected)}\nActual:   {Show(actual)}");
            return;
        }
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) Fail($"Expected: {Show(expected)}\nActual:   {Show(actual)}");
    }

    public static void Equal<T>(IEnumerable<T>? expected, IEnumerable<T>? actual)
    {
        if (expected is null || actual is null) { if (!ReferenceEquals(expected, actual)) Fail($"Expected: {Show(expected)}\nActual:   {Show(actual)}"); return; }
        var e = expected.ToList();
        var a = actual.ToList();
        if (e.Count != a.Count || !e.Zip(a).All(p => EqualityComparer<T>.Default.Equals(p.First, p.Second))) Fail($"Expected: {Show(e)}\nActual:   {Show(a)}");
    }

    public static void Equal(string? expected, string? actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal)) Fail($"Expected: {Show(expected)}\nActual:   {Show(actual)}");
    }

    public static void Equal(double expected, double actual, int precision)
    {
        if (Math.Round(expected, precision) != Math.Round(actual, precision)) Fail($"Expected: {expected} (rounded to {precision})\nActual:   {actual}");
    }

    public static void Equal(double expected, double actual, double tolerance)
    {
        if (!(Math.Abs(expected - actual) <= tolerance)) Fail($"Expected: {expected} (+/- {tolerance})\nActual:   {actual}");
    }

    public static void Equal(float expected, float actual, float tolerance)
    {
        if (!(MathF.Abs(expected - actual) <= tolerance)) Fail($"Expected: {expected} (+/- {tolerance})\nActual:   {actual}");
    }

    public static void Equal(string? expected, string? actual, bool ignoreCase)
    {
        if (!string.Equals(expected, actual, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) Fail($"Expected: {Show(expected)}\nActual:   {Show(actual)}");
    }

    public static void NotEqual<T>(T expected, T actual)
    {
        if (EqualityComparer<T>.Default.Equals(expected, actual)) Fail($"Did not expect: {Show(actual)}");
    }

    public static void Same(object? expected, object? actual) { if (!ReferenceEquals(expected, actual)) Fail("Expected the same instance"); }
    public static void NotSame(object? expected, object? actual) { if (ReferenceEquals(expected, actual)) Fail("Expected different instances"); }

    public static void Empty(IEnumerable collection) { if (collection.Cast<object?>().Any()) Fail("Expected an empty collection, got " + Show(collection)); }
    public static void NotEmpty(IEnumerable collection) { if (!collection.Cast<object?>().Any()) Fail("Expected a collection with items"); }

    public static T Single<T>(IEnumerable<T> collection)
    {
        var list = collection.Take(2).ToList();
        if (list.Count != 1) Fail($"Expected exactly one item, got {(list.Count == 0 ? "none" : "more")}");
        return list[0];
    }

    public static void Single<T>(IEnumerable<T> collection, T expected) { Equal(expected, Single(collection)); }

    public static void Contains<T>(T expected, IEnumerable<T> collection) { if (!collection.Contains(expected)) Fail($"Item not found: {Show(expected)} in {Show(collection)}"); }
    public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter) { if (!collection.Any(x => filter(x))) Fail("No item matched the predicate in " + Show(collection)); }
    public static void Contains(string expectedSubstring, string? actual) { if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal)) Fail($"Substring {Show(expectedSubstring)} not found in {Show(actual)}"); }
    public static void Contains(string expectedSubstring, string? actual, StringComparison comparison) { if (actual is null || !actual.Contains(expectedSubstring, comparison)) Fail($"Substring {Show(expectedSubstring)} not found in {Show(actual)}"); }
    public static void DoesNotContain<T>(T expected, IEnumerable<T> collection) { if (collection.Contains(expected)) Fail($"Item found: {Show(expected)}"); }
    public static void DoesNotContain<T>(IEnumerable<T> collection, Predicate<T> filter) { if (collection.Any(x => filter(x))) Fail("An item matched the predicate"); }
    public static void DoesNotContain(string unexpected, string? actual) { if (actual is not null && actual.Contains(unexpected, StringComparison.Ordinal)) Fail($"Substring {Show(unexpected)} found in {Show(actual)}"); }
    public static void StartsWith(string expected, string? actual) { if (actual is null || !actual.StartsWith(expected, StringComparison.Ordinal)) Fail($"{Show(actual)} does not start with {Show(expected)}"); }
    public static void EndsWith(string expected, string? actual) { if (actual is null || !actual.EndsWith(expected, StringComparison.Ordinal)) Fail($"{Show(actual)} does not end with {Show(expected)}"); }

    public static void InRange<T>(T actual, T low, T high) where T : IComparable
    {
        if (actual.CompareTo(low) < 0 || actual.CompareTo(high) > 0) Fail($"Value {actual} not in range [{low}, {high}]");
    }

    public static void All<T>(IEnumerable<T> collection, Action<T> action) { foreach (var item in collection) action(item); }

    public static T IsType<T>(object? o)
    {
        if (o is null || o.GetType() != typeof(T)) Fail($"Expected type {typeof(T).Name}, got {o?.GetType().Name ?? "null"}");
        return (T)o!;
    }

    public static T IsAssignableFrom<T>(object? o)
    {
        if (o is not T t) { Fail($"Expected a {typeof(T).Name}, got {o?.GetType().Name ?? "null"}"); return default!; }
        return t;
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (Exception ex)
        {
            if (ex.GetType() == typeof(T)) return (T)ex;
            Fail($"Expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message}");
        }
        Fail($"Expected {typeof(T).Name}, but nothing was thrown");
        return null!;
    }

    public static T Throws<T>(Func<object?> action) where T : Exception => Throws<T>(() => { action(); });

    public static T ThrowsAny<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (Exception ex)
        {
            if (ex is T t) return t;
            Fail($"Expected {typeof(T).Name} (or a kind of it), got {ex.GetType().Name}: {ex.Message}");
        }
        Fail($"Expected {typeof(T).Name}, but nothing was thrown");
        return null!;
    }

    public static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (Exception ex)
        {
            if (ex.GetType() == typeof(T)) return (T)ex;
            Fail($"Expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message}");
        }
        Fail($"Expected {typeof(T).Name}, but nothing was thrown");
        return null!;
    }
}

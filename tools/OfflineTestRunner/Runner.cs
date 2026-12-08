// Runs the tests in this assembly: every public method marked [Fact] or [Theory] (with each [InlineData]), a new instance of its class for each run, and
// IDisposable classes disposed after. It prints one line for each failure and a summary, and exits with 1 if any test failed.
using System.Diagnostics;
using System.Reflection;
using Xunit;

namespace OfflineTestRunner;

internal static class Runner
{
    private static int Main(string[] args)
    {
        var filter = args.Length > 0 ? args[0] : null;
        var assembly = Assembly.GetEntryAssembly()!;
        int passed = 0, failed = 0, skipped = 0;
        var failures = new List<string>();
        var clock = Stopwatch.StartNew();

        foreach (var type in assembly.GetTypes().Where(t => t.IsClass && t.IsPublic && !t.IsAbstract).OrderBy(t => t.FullName))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(m => m.MetadataToken))
            {
                var fact = method.GetCustomAttribute<FactAttribute>();
                if (fact is null) continue;
                var name = type.Name + "." + method.Name;
                if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                if (fact.Skip is not null) { skipped++; continue; }

                var rows = method.GetCustomAttributes<InlineDataAttribute>().Select(a => a.Data).ToList();
                if (fact is not TheoryAttribute) rows = new List<object?[]> { Array.Empty<object?>() };
                else if (rows.Count == 0) { failures.Add($"FAIL {name}: a theory without data"); failed++; continue; }

                foreach (var row in rows)
                {
                    var label = row.Length == 0 ? name : name + "(" + string.Join(", ", row.Select(r => r?.ToString() ?? "null")) + ")";
                    try
                    {
                        var instance = Activator.CreateInstance(type)!;
                        try
                        {
                            var parameters = method.GetParameters();
                            var values = row.Select((v, i) => v is null || i >= parameters.Length ? v : Convert(v, parameters[i].ParameterType)).ToArray();
                            var result = method.Invoke(instance, values);
                            if (result is Task task) task.GetAwaiter().GetResult();
                        }
                        finally { (instance as IDisposable)?.Dispose(); }
                        passed++;
                    }
                    catch (Exception ex)
                    {
                        var inner = ex is TargetInvocationException { InnerException: not null } t ? t.InnerException! : ex;
                        failed++;
                        failures.Add($"FAIL {label}\n     {inner.GetType().Name}: {inner.Message.Replace("\n", "\n     ")}\n     {FirstFrame(inner)}");
                    }
                }
            }
        }

        foreach (var f in failures) Console.WriteLine(f);
        Console.WriteLine($"{assembly.GetName().Name}: {passed} passed, {failed} failed, {skipped} skipped ({clock.ElapsedMilliseconds} ms)");
        return failed == 0 ? 0 : 1;
    }

    private static object? Convert(object value, Type to)
    {
        var target = Nullable.GetUnderlyingType(to) ?? to;
        if (target.IsInstanceOfType(value)) return value;
        if (target.IsEnum) return Enum.ToObject(target, value);
        return System.Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string FirstFrame(Exception ex) =>
        (ex.StackTrace ?? string.Empty).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains(".cs")) ?? string.Empty;
}

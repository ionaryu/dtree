using System.Globalization;

namespace DriveTree.Tests;

internal static class TestRunner
{
    private static int _passed;
    private static int _failed;

    public static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"PASS  {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"FAIL  {name}");
            Console.WriteLine($"      {ex.GetType().Name}: {ex.Message}");
            if (ex is not TestFailure)
                Console.WriteLine(ex.StackTrace);
        }
    }

    public static int Finish()
    {
        Console.WriteLine();
        Console.WriteLine($"Tests: {_passed + _failed}, passed: {_passed}, failed: {_failed}");
        return _failed == 0 ? 0 : 1;
    }
}

internal sealed class TestFailure : Exception
{
    public TestFailure(string message) : base(message)
    {
    }
}

internal static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition)
            throw new TestFailure(message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new TestFailure($"{message}: expected <{expected}>, actual <{actual}>");
    }

    public static void Near(double expected, double actual, double tolerance, string message)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            throw new TestFailure($"{message}: expected {expected.ToString("R", CultureInfo.InvariantCulture)} ± {tolerance.ToString("R", CultureInfo.InvariantCulture)}, actual {actual.ToString("R", CultureInfo.InvariantCulture)}");
    }

    public static void Throws<TException>(Action action, string message) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }
        catch (Exception ex)
        {
            throw new TestFailure($"{message}: expected {typeof(TException).Name}, got {ex.GetType().Name}");
        }
        throw new TestFailure($"{message}: expected {typeof(TException).Name}, but nothing was thrown");
    }
}

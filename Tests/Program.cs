using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Vrime.Tests;

internal static class Check
{
    internal static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{expression}: expected [{expected}], got [{actual}]");
    }

    internal static void True(bool condition, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (!condition) throw new InvalidOperationException($"Expected {expression}");
    }

    internal static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        foreach (Action run in new Action[] { EditingTests.Run, ChatboxTests.Run, MirrorTests.Run, SessionTests.Run,
                     InteractionTests.Run, SteamTests.Run, TriggerCaptureTests.Run })
        {
            run();
            Console.WriteLine($"PASS {run.Method.DeclaringType.Name}");
        }
    }
}

namespace HRE.Tests;

/// <summary>
/// The tests that show windows and check which control has the keyboard. Windows gives the
/// keyboard to one window at a time: a window shown by a test on another thread would take it
/// from the window being checked. These tests run one at a time, and never beside each other.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ShownWindows {
    public const string Name = "Shown windows";
}

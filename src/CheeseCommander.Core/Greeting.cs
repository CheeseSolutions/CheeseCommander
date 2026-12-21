namespace CheeseCommander.Core;

/// <summary>A placeholder for the domain: replace it with CheeseCommander's first real type.</summary>
public static class Greeting
{
    public static string For(string name) =>
        string.IsNullOrWhiteSpace(name) ? "Hello from CheeseCommander." : $"Hello, {name.Trim()}, from CheeseCommander.";
}

using CheeseCommander.Core;

namespace CheeseCommander.Core.Tests;

public sealed class GreetingTests
{
    [Theory]
    [InlineData("", "Hello from CheeseCommander.")]
    [InlineData("  Ada ", "Hello, Ada, from CheeseCommander.")]
    public void Greets(string name, string expected) => Assert.Equal(expected, Greeting.For(name));
}

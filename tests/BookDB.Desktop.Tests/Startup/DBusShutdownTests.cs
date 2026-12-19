using System;
using BookDB.Desktop.Startup;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>
/// The shutdown cleanup reaches into Avalonia's internal DBus helper by name, and degrades to a silent no-op when
/// the name moves. This fails the upgrade that moves it instead, so the Wayland crash banner cannot quietly return.
/// </summary>
public sealed class DBusShutdownTests
{
    [Fact]
    public void AvaloniasSharedDBusConnectionField_IsStillWhereTheCleanupLooks()
    {
        var field = DBusShutdown.FindDefaultConnectionField();

        Assert.NotNull(field);
        Assert.True(field.IsStatic);
        Assert.True(typeof(IDisposable).IsAssignableFrom(field.FieldType), $"{field.FieldType} cannot be disposed");
    }
}

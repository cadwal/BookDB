using System;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Desktop.UpdateCheck;
using BookDB.Desktop.Windows;
using Xunit;

namespace BookDB.Desktop.Tests.Windows;

/// <summary>Each way BookDB is installed is told its own way to update, and a Store install no other.</summary>
public sealed class UpdateHintTests
{
    [Theory]
    [InlineData(InstallChannel.Winget, WindowService.CopyCommandResult)]
    [InlineData(InstallChannel.AppMan, WindowService.CopyCommandResult)]
    [InlineData(InstallChannel.GitHub, WindowService.OpenGitHubResult)]
    [InlineData(InstallChannel.Store, null)]
    public void TheHint_OffersTheChannelsOwnAction(InstallChannel channel, string? action)
    {
        var (spec, command) = WindowService.UpdateHint(channel, "4.3.0", "4.2.0");

        Assert.Equal(action, spec.Buttons.Select(button => button.Result).OfType<string>().SingleOrDefault());
        Assert.Equal(action == WindowService.CopyCommandResult, command is not null);
    }

    [Fact]
    public void AStoreInstall_IsToldTheStoreUpdatesIt()
    {
        var (spec, _) = WindowService.UpdateHint(InstallChannel.Store, "4.3.0", "4.2.0");

        Assert.EndsWith(Resources.Settings_General_StoreUpdates, spec.Body, StringComparison.Ordinal);
    }
}

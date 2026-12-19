using System;
using System.Collections.Generic;
using BookDB.Desktop.Startup;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>What a UI-thread exception does, by whether the main window is there to carry on in.</summary>
public sealed class UiThreadExceptionHandlerTests
{
    private readonly List<string> _steps = [];
    private bool _mainWindowUp;

    private UiThreadExceptionHandler Handler() => new(
        () => _mainWindowUp,
        exception =>
        {
            if (exception is not TimeoutException)
                return false;
            _steps.Add("indicator");
            return true;
        },
        _ => _steps.Add("fault"),
        _ => _steps.Add("note"),
        () => _steps.Add("exit"));

    [Fact]
    public void AConnectionLostBeforeTheMainWindow_EndsTheProcess()
    {
        Handler().Handle(new TimeoutException());

        Assert.Equal(["note", "exit"], _steps);
    }

    [Fact]
    public void AStartupFaultThatRepeats_IsReportedOnce()
    {
        var handler = Handler();

        handler.FailStartup(new InvalidOperationException());
        handler.Handle(new InvalidOperationException());
        handler.Handle(new TimeoutException());

        Assert.Equal(["note", "exit"], _steps);
    }

    [Fact]
    public void WithTheMainWindowUp_ALostConnectionGoesToTheIndicator_AndAFaultFailsTheAction()
    {
        _mainWindowUp = true;
        var handler = Handler();

        handler.Handle(new TimeoutException());
        handler.Handle(new InvalidOperationException());

        Assert.Equal(["indicator", "fault"], _steps);
    }
}

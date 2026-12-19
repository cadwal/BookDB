using System;
using System.Net.Sockets;
using System.Security.Authentication;
using BookDB.Data.Interfaces;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

public sealed class PostgresConnectionProberClassifyTests
{
    [Fact]
    public void Classify_Timeout_ReturnsTimeout()
        => Assert.Equal(ConnectionProbeStatus.Timeout, PostgresConnectionProber.Classify(new TimeoutException()));

    [Fact]
    public void Classify_ConnectionRefused_ReturnsConnectionRefused()
        => Assert.Equal(
            ConnectionProbeStatus.ConnectionRefused,
            PostgresConnectionProber.Classify(new SocketException((int)SocketError.ConnectionRefused)));

    [Fact]
    public void Classify_AuthenticationException_ReturnsTlsError()
        => Assert.Equal(ConnectionProbeStatus.TlsError, PostgresConnectionProber.Classify(new AuthenticationException()));

    [Fact]
    public void Classify_WrappedTimeout_IsFoundInInnerChain()
        => Assert.Equal(
            ConnectionProbeStatus.Timeout,
            PostgresConnectionProber.Classify(new Exception("outer", new TimeoutException())));

    [Fact]
    public void Classify_UnrecognisedException_ReturnsUnknown()
        => Assert.Equal(ConnectionProbeStatus.Unknown, PostgresConnectionProber.Classify(new InvalidOperationException()));

    [Theory]
    [InlineData(11, 11)] // PostgreSQL 11 lacks the stored generated column the schema needs
    [InlineData(9, 6)]
    public void IsSupportedVersion_BelowMinimum_IsFalse(int major, int minor)
        => Assert.False(PostgresConnectionProber.IsSupportedVersion(new Version(major, minor)));

    [Theory]
    [InlineData(12, 0)] // first version with GENERATED ALWAYS AS … STORED
    [InlineData(16, 3)]
    public void IsSupportedVersion_AtOrAboveMinimum_IsTrue(int major, int minor)
        => Assert.True(PostgresConnectionProber.IsSupportedVersion(new Version(major, minor)));
}

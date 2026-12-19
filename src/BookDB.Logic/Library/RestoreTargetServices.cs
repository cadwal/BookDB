using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Library;

/// <summary>An explicit restore target's services (its context factory, identity resync, and safety-backup service).</summary>
public sealed record RestoreTargetServices(
    IDbContextFactory<BookDbContext> Factory, IIdentitySequenceResync Resync, IBackupService Backup);

using Microsoft.EntityFrameworkCore;

namespace A1_EventSignup.Data;

// Keep SQLite migrations independent of the existing SQL Server migration history.
public sealed class SqliteApplicationDbContext(DbContextOptions<SqliteApplicationDbContext> options)
    : ApplicationDbContext(options);

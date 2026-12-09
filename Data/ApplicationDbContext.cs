using A1_EventSignup.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
namespace A1_EventSignup.Data;
public class ApplicationDbContext : IdentityDbContext<IdentityUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    protected ApplicationDbContext(DbContextOptions options) : base(options) { }

    public DbSet<Event> Events => Set<Event>();
    public DbSet<Attendee> Attendees => Set<Attendee>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Attendee>().Property(a => a.Id).HasMaxLength(36);
        modelBuilder.Entity<Attendee>().HasOne<IdentityUser>().WithMany()
            .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Attendee>().HasIndex(a => new { a.EventId, a.UserId }).IsUnique();
        modelBuilder.Entity<Event>().HasOne<IdentityUser>().WithMany()
            .HasForeignKey(e => e.OrganizerUserId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Event>().HasMany(e => e.Attendees).WithOne()
            .HasForeignKey(a => a.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}

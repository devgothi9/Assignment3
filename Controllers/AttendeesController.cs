using System.Security.Claims;
using A1_EventSignup.Data;
using A1_EventSignup.Hubs;
using A1_EventSignup.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
namespace A1_EventSignup.Controllers;

[Authorize]
[Route("events/{eventId:int}/attendees")]
public class AttendeesController(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    IHubContext<EventHub, IEventClient> hub) : Controller
{
    [HttpPost("register"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Register([FromRoute] int eventId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        var item = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId);
        if (item is null) return NotFound();

        var registrations = db.Attendees.Where(a => a.EventId == eventId && a.UserId == userId);
        if (await registrations.AnyAsync())
            return EventDetails(eventId, "You are already registered for this event.");

        var user = await users.FindByIdAsync(userId);
        if (user?.Email is not { Length: > 0 } email) return Challenge();

        var name = email.Split('@', 2)[0];
        var attendee = new Attendee
        {
            EventId = eventId,
            UserId = userId,
            Email = email,
            Name = name[..Math.Min(name.Length, 100)]
        };
        db.Attendees.Add(attendee);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // The unique index also protects against simultaneous registration requests.
            if (await registrations.AnyAsync())
                return EventDetails(eventId, "You are already registered for this event.");
            if (!await db.Events.AnyAsync(e => e.Id == eventId)) return NotFound();
            throw;
        }

        var update = PublishAttendees(eventId, attendee.Name);
        if (item.OrganizerUserId is { } organizerUserId)
        {
            await Task.WhenAll(update, hub.Clients.User(organizerUserId)
                .OrganizerNotification($"{email} just registered for your {item.Title}."));
        }
        else
        {
            await update;
        }

        return EventDetails(eventId, "You are registered for this event.");
    }

    [HttpPost("unregister"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Unregister([FromRoute] int eventId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();
        if (!await db.Events.AnyAsync(e => e.Id == eventId)) return NotFound();

        var removed = await db.Attendees.Where(a => a.EventId == eventId && a.UserId == userId)
            .ExecuteDeleteAsync();
        if (removed == 0)
            return EventDetails(eventId, "You do not have a registration for this event.");

        await PublishAttendees(eventId);
        return EventDetails(eventId, "Your registration was cancelled.");
    }

    [HttpGet("")]
    public async Task<IActionResult> Index([FromRoute] int eventId)
    {
        var item = await db.Events.AsNoTracking().Include(e => e.Attendees).SingleOrDefaultAsync(e => e.Id == eventId);
        return item is null ? NotFound() : View(item);
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("create")]
    public async Task<IActionResult> Create([FromRoute] int eventId)
        => await SetEvent(eventId) ? View(new AttendeeForm()) : NotFound();

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("create"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromRoute] int eventId, AttendeeForm form)
    {
        if (!await SetEvent(eventId)) return NotFound();
        if (!ModelState.IsValid) return View(form);
        var attendee = new Attendee { EventId = eventId, Name = form.Name.Trim(), Email = form.Email.Trim() };
        db.Attendees.Add(attendee);
        await db.SaveChangesAsync();
        await PublishAttendees(eventId);
        TempData["Message"] = "Attendee registered.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpGet("{attendeeId}")]
    public async Task<IActionResult> Details([FromRoute] int eventId, [FromRoute] string attendeeId)
    {
        if (!await SetEvent(eventId)) return NotFound();
        var item = await FindAttendee(eventId, attendeeId);
        return item is null ? NotFound() : View(item);
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("{attendeeId}/edit")]
    public async Task<IActionResult> Edit([FromRoute] int eventId, [FromRoute] string attendeeId)
    {
        if (!await SetEvent(eventId)) return NotFound();
        var item = await FindAttendee(eventId, attendeeId);
        return item is null ? NotFound() : View(new AttendeeForm { Name = item.Name, Email = item.Email });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("{attendeeId}/edit"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] int eventId, [FromRoute] string attendeeId, AttendeeForm form)
    {
        if (!await SetEvent(eventId)) return NotFound();
        var item = await FindAttendee(eventId, attendeeId);
        if (item is null) return NotFound();
        if (!ModelState.IsValid) return View(form);
        item.Name = form.Name.Trim();
        item.Email = form.Email.Trim();
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return NotFound(); }
        await PublishAttendees(eventId);
        TempData["Message"] = "Attendee updated.";
        return RedirectToAction(nameof(Details), new { eventId, attendeeId });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("{attendeeId}/delete")]
    public async Task<IActionResult> Delete([FromRoute] int eventId, [FromRoute] string attendeeId)
    {
        if (!await SetEvent(eventId)) return NotFound();
        var item = await FindAttendee(eventId, attendeeId);
        return item is null ? NotFound() : View(item);
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("{attendeeId}/delete"), ValidateAntiForgeryToken, ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int eventId, [FromRoute] string attendeeId)
    {
        if (!await SetEvent(eventId)) return NotFound();
        var item = await FindAttendee(eventId, attendeeId);
        if (item is null) return NotFound();
        db.Attendees.Remove(item);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return NotFound(); }
        await PublishAttendees(eventId);
        TempData["Message"] = "Attendee deleted.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    private async Task PublishAttendees(int eventId, string? attendeeName = null)
    {
        var count = await db.Attendees.CountAsync(a => a.EventId == eventId);
        await Task.WhenAll(
            hub.Clients.Group(EventHub.EventGroup(eventId)).AttendeesChanged(count, attendeeName),
            hub.Clients.Group(EventHub.GuestGroup(eventId)).AttendeesChanged(count, null),
            hub.Clients.Group(EventHub.EventListGroup).EventsChanged());
    }

    private IActionResult EventDetails(int eventId, string message)
    {
        TempData["Message"] = message;
        return RedirectToAction(nameof(EventController.Details), "Event", new { eventId });
    }

    private Task<Attendee?> FindAttendee(int eventId, string attendeeId)
        => db.Attendees.SingleOrDefaultAsync(a => a.EventId == eventId && a.Id == attendeeId);

    private async Task<bool> SetEvent(int eventId)
    {
        var item = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId);
        if (item is null) return false;
        ViewData["EventId"] = eventId;
        ViewData["EventTitle"] = item.Title;
        return true;
    }
}

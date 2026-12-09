using System.Security.Claims;
using A1_EventSignup.Data;
using A1_EventSignup.Hubs;
using A1_EventSignup.Models;
using A1_EventSignup.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
namespace A1_EventSignup.Controllers;

[Authorize]
[Route("events")]
public class EventController(
    ApplicationDbContext db,
    IBannerStorage banners,
    IHubContext<EventHub, IEventClient> hub) : Controller
{
    [AllowAnonymous]
    [HttpGet("")]
    [HttpGet("/Event")]
    [HttpGet("/Event/Index")]
    public async Task<IActionResult> Index()
        => View(await LoadEvents(HttpContext.RequestAborted));

    // The events list page reloads this partial when SignalR reports a change.
    [AllowAnonymous]
    [HttpGet("list-feed")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> EventListFeed(CancellationToken cancellationToken)
        => PartialView("_EventList", await LoadEvents(cancellationToken));

    [AllowAnonymous]
    [HttpGet("{eventId:int}")]
    public async Task<IActionResult> Details([FromRoute] int eventId)
    {
        var item = await db.Events.AsNoTracking().Include(e => e.Attendees)
            .SingleOrDefaultAsync(e => e.Id == eventId);
        return item is null ? EventNotFound() : View(item);
    }

    [AllowAnonymous]
    [HttpGet("{eventId:int}/attendee-feed")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> AttendeeFeed([FromRoute] int eventId, CancellationToken cancellationToken)
    {
        var item = await db.Events.AsNoTracking().Include(e => e.Attendees)
            .SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken);
        return item is null ? NotFound() : PartialView("_AttendeeFeed", item);
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("create")]
    public IActionResult Create()
    {
        ViewData["StorageConfigured"] = banners.IsConfigured;
        return View(new EventForm { Date = DateTime.Today.AddDays(1).AddHours(10) });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("create"), ValidateAntiForgeryToken, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Create(EventForm form, CancellationToken cancellationToken)
    {
        ViewData["StorageConfigured"] = banners.IsConfigured;
        if (!ModelState.IsValid) return View(form);
        var organizerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (organizerUserId is null) return Challenge();
        var url = await UploadBanner(form.Banner, cancellationToken);
        if (!ModelState.IsValid) return View(form);
        var item = new Event { Title = form.Title.Trim(), Description = form.Description.Trim(),
            Date = form.Date!.Value, Location = form.Location.Trim(), BannerUrl = url ?? "",
            OrganizerUserId = organizerUserId };
        db.Events.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        await hub.Clients.Group(EventHub.EventListGroup).EventsChanged();
        TempData["Message"] = "Event created.";
        return RedirectToAction(nameof(Details), new { eventId = item.Id });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("{eventId:int}/edit")]
    public async Task<IActionResult> Edit([FromRoute] int eventId)
    {
        var item = await db.Events.FindAsync(eventId);
        if (item is null) return EventNotFound();
        ViewData["StorageConfigured"] = banners.IsConfigured;
        return View(new EventForm { Title = item.Title, Description = item.Description, Date = item.Date,
            Location = item.Location, CurrentBannerUrl = item.BannerUrl });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("{eventId:int}/edit"), ValidateAntiForgeryToken, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Edit([FromRoute] int eventId, EventForm form, CancellationToken cancellationToken)
    {
        var item = await db.Events.FindAsync([eventId], cancellationToken);
        if (item is null) return EventNotFound();
        form.CurrentBannerUrl = item.BannerUrl;
        ViewData["StorageConfigured"] = banners.IsConfigured;
        if (!ModelState.IsValid) return View(form);
        var url = await UploadBanner(form.Banner, cancellationToken);
        if (!ModelState.IsValid) return View(form);
        item.Title = form.Title.Trim();
        item.Description = form.Description.Trim();
        item.Date = form.Date!.Value;
        item.Location = form.Location.Trim();
        if (url is not null) item.BannerUrl = url;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return EventNotFound(); }
        await hub.Clients.Group(EventHub.EventListGroup).EventsChanged();
        TempData["Message"] = "Event updated.";
        return RedirectToAction(nameof(Details), new { eventId });
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpGet("{eventId:int}/delete")]
    public async Task<IActionResult> Delete([FromRoute] int eventId)
    {
        var item = await db.Events.AsNoTracking().Include(e => e.Attendees).SingleOrDefaultAsync(e => e.Id == eventId);
        return item is null ? EventNotFound() : View(item);
    }

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("{eventId:int}/delete"), ValidateAntiForgeryToken, ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed([FromRoute] int eventId)
    {
        var item = await db.Events.FindAsync(eventId);
        if (item is null) return EventNotFound();
        db.Events.Remove(item);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return EventNotFound(); }
        // Remove the event from every open list page and send its viewers back to the list.
        await Task.WhenAll(
            hub.Clients.Group(EventHub.EventListGroup).EventsChanged(),
            hub.Clients.Groups(EventHub.EventGroup(eventId), EventHub.GuestGroup(eventId)).EventDeleted(eventId));
        TempData["Message"] = "Event and its attendee registrations deleted.";
        return RedirectToAction(nameof(Index));
    }

    // Assignment 1 bookmarked URLs still open the event's attendee page.
    [HttpGet("/Event/ManageAttendees/{id:int?}")]
    public IActionResult ManageAttendees(int id)
        => RedirectToAction("Index", "Attendees", new { eventId = id });

    [Authorize(Roles = EventRoles.Organizer)]
    [HttpPost("/Event/SignUp"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SignUp(int id, AttendeeForm form)
    {
        if (!await db.Events.AnyAsync(e => e.Id == id)) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewData["EventId"] = id;
            ViewData["EventTitle"] = await db.Events.Where(e => e.Id == id).Select(e => e.Title).SingleAsync();
            return View("~/Views/Attendees/Create.cshtml", form);
        }
        db.Attendees.Add(new Attendee { EventId = id, Name = form.Name.Trim(), Email = form.Email.Trim() });
        await db.SaveChangesAsync();
        TempData["Message"] = "Attendee registered.";
        return RedirectToAction("Index", "Attendees", new { eventId = id });
    }

    private async Task<string?> UploadBanner(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null) return null;
        try { return await banners.UploadAsync(file, cancellationToken); }
        catch (BannerUploadException ex) { ModelState.AddModelError(nameof(EventForm.Banner), ex.Message); return null; }
    }

    private Task<List<Event>> LoadEvents(CancellationToken cancellationToken)
        => db.Events.AsNoTracking().Include(e => e.Attendees).OrderBy(e => e.Date).ToListAsync(cancellationToken);

    // A friendly page (still HTTP 404) for links to an event that has been deleted.
    private ViewResult EventNotFound()
    {
        var result = View("EventNotFound");
        result.StatusCode = StatusCodes.Status404NotFound;
        return result;
    }
}

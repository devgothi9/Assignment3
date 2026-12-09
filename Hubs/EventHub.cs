using Microsoft.AspNetCore.SignalR;

namespace A1_EventSignup.Hubs;

public interface IEventClient
{
    Task AttendeesChanged(int count, string? attendeeName);
    Task OrganizerNotification(string message);
    Task EventsChanged();
    Task EventDeleted(int eventId);
}

public sealed class EventHub : Hub<IEventClient>
{
    public Task JoinEvent(int eventId)
    {
        if (eventId <= 0)
            throw new HubException("Invalid event ID.");

        var group = Context.User?.Identity?.IsAuthenticated == true
            ? EventGroup(eventId)
            : GuestGroup(eventId);
        return Groups.AddToGroupAsync(Context.ConnectionId, group);
    }

    // Clients on the events list page refresh it whenever an event or its attendee count changes.
    public Task JoinEventList() => Groups.AddToGroupAsync(Context.ConnectionId, EventListGroup);

    internal const string EventListGroup = "event-list";
    internal static string EventGroup(int eventId) => $"event-{eventId}";
    internal static string GuestGroup(int eventId) => $"event-{eventId}-guests";
}

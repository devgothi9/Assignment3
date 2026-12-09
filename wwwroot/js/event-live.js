(() => {
    const feed = document.getElementById("event-attendee-feed");
    const listFeed = document.getElementById("event-list-feed");
    const liveStatus = document.getElementById("event-live-status");
    const notifications = document.getElementById("organizer-notifications");
    const connection = new signalR.HubConnectionBuilder()
        .withUrl(document.currentScript.dataset.hubUrl)
        .withAutomaticReconnect()
        .build();
    let feedRequest;
    let listRequest;

    function setStatus(message) {
        if (liveStatus) liveStatus.textContent = message;
    }

    async function refreshFeed() {
        feedRequest?.abort();
        const request = new AbortController();
        feedRequest = request;

        try {
            const response = await fetch(feed.dataset.feedUrl, { signal: request.signal });
            if (!response.ok) throw new Error("The attendee list could not be loaded.");
            const html = await response.text();
            if (!request.signal.aborted) feed.innerHTML = html;
        } catch (error) {
            if (!request.signal.aborted) setStatus(error.message);
        }
    }

    async function refreshList() {
        listRequest?.abort();
        const request = new AbortController();
        listRequest = request;

        try {
            const response = await fetch(listFeed.dataset.feedUrl, { signal: request.signal });
            if (response.ok && !request.signal.aborted) listFeed.innerHTML = await response.text();
        } catch {
            // Keep showing the current list; the next change or reconnect will refresh it.
        }
    }

    async function joinGroups() {
        if (listFeed) {
            await connection.invoke("JoinEventList");
            await refreshList();
        }
        if (!feed) return;
        await connection.invoke("JoinEvent", Number(feed.dataset.eventId));
        setStatus("Live updates connected.");
        await refreshFeed();
    }

    if (feed) {
        connection.on("AttendeesChanged", async (count, attendeeName) => {
            const headingCount = document.getElementById("attendee-count");
            headingCount.textContent = count;
            setStatus(attendeeName ? `${attendeeName} just registered.` : "Attendee list updated.");
            await refreshFeed();
        });
    }

    if (listFeed) {
        connection.on("EventsChanged", refreshList);
    }

    if (feed) {
        connection.on("EventDeleted", eventId => {
            if (eventId !== Number(feed.dataset.eventId)) return;
            const notice = document.createElement("div");
            notice.className = "alert alert-warning";
            notice.setAttribute("role", "alert");
            notice.textContent = "This event was deleted by the organizer. Returning to the events list…";
            document.getElementById("main")?.prepend(notice);
            window.setTimeout(() => window.location.replace(feed.dataset.listUrl), 2500);
        });
    }

    if (notifications) {
        connection.on("OrganizerNotification", message => {
            const notice = document.createElement("p");
            notice.className = "alert alert-info";
            notice.textContent = message;
            notifications.prepend(notice);
        });
    }

    connection.onreconnecting(() => setStatus("Reconnecting live updates…"));
    connection.onreconnected(async () => {
        try {
            await joinGroups();
        } catch {
            setStatus("Live updates could not resume. Reload the page to reconnect.");
        }
    });
    connection.onclose(() => {
        setStatus("Live updates disconnected. Reconnecting…");
        window.setTimeout(start, 5000);
    });

    async function start() {
        try {
            await connection.start();
        } catch {
            setStatus("Live updates could not connect. Retrying…");
            window.setTimeout(start, 5000);
            return;
        }

        try {
            await joinGroups();
        } catch {
            setStatus("Live updates could not start. Reload the page to reconnect.");
        }
    }

    // A page restored by the Back button may show events that were deleted meanwhile.
    window.addEventListener("pageshow", event => {
        if (event.persisted) window.location.reload();
    });

    void start();
})();

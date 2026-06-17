window.familyHubCalendar = {
    init: function (elementId, events, dotNetHelper) {
        return new Promise((resolve) => {
            function tryInit(attempt) {
                const el = document.getElementById(elementId);
                if (!el) {
                    if (attempt < 40) {
                        window.setTimeout(() => tryInit(attempt + 1), 50);
                        return;
                    }
                    resolve(false);
                    return;
                }

                if (!window.FullCalendar) {
                    if (attempt < 40) {
                        window.setTimeout(() => tryInit(attempt + 1), 50);
                        return;
                    }
                    resolve(false);
                    return;
                }

                try {
                    if (el._calendar) {
                        el._calendar.destroy();
                        el._calendar = null;
                    }

                    const calendar = new FullCalendar.Calendar(el, {
                        initialView: 'dayGridMonth',
                        fixedWeekCount: false,
                        showNonCurrentDates: true,
                        headerToolbar: false,
                        height: 'auto',
                        dayMaxEventRows: 3,
                        events: events ?? [],
                        eventTimeFormat: { hour: '2-digit', minute: '2-digit', hour12: false },
                        eventClick: function (info) {
                            if (!dotNetHelper || !info || !info.event) return;
                            dotNetHelper.invokeMethodAsync('OnCalendarEventClick', info.event.id);
                        }
                    });

                    calendar.render();
                    el._calendar = calendar;
                    resolve(true);
                } catch (err) {
                    console.error('Family Hub calendar init failed', err);
                    resolve(false);
                }
            }

            tryInit(0);
        });
    },

    prev: function (elementId) {
        const calendar = document.getElementById(elementId)?._calendar;
        if (!calendar) return '';
        calendar.prev();
        return calendar.view.title;
    },

    next: function (elementId) {
        const calendar = document.getElementById(elementId)?._calendar;
        if (!calendar) return '';
        calendar.next();
        return calendar.view.title;
    },

    today: function (elementId) {
        const calendar = document.getElementById(elementId)?._calendar;
        if (!calendar) return '';
        calendar.today();
        return calendar.view.title;
    },

    setEvents: function (elementId, events) {
        const calendar = document.getElementById(elementId)?._calendar;
        if (!calendar) return false;
        calendar.removeAllEvents();
        calendar.addEventSource(events ?? []);
        return true;
    }
};

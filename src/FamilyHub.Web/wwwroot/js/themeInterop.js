window.familyHubTheme = {
    storageKey: 'fh-theme',

    prefersDark: function () {
        return window.matchMedia('(prefers-color-scheme: dark)').matches;
    },

    resolve: function () {
        const stored = localStorage.getItem(this.storageKey);
        if (stored === 'dark') return true;
        if (stored === 'light') return false;
        return this.prefersDark();
    },

    set: function (isDark) {
        localStorage.setItem(this.storageKey, isDark ? 'dark' : 'light');
        this.applyDocumentTheme(isDark);
    },

    applyDocumentTheme: function (isDark) {
        document.documentElement.setAttribute('data-fh-theme', isDark ? 'dark' : 'light');
    },

    watch: function (dotNetRef) {
        if (window.familyHubTheme._media) {
            window.familyHubTheme._media.removeEventListener('change', window.familyHubTheme._handler);
        }

        const media = window.matchMedia('(prefers-color-scheme: dark)');
        const handler = function () {
            if (localStorage.getItem(window.familyHubTheme.storageKey)) return;
            const isDark = media.matches;
            window.familyHubTheme.applyDocumentTheme(isDark);
            dotNetRef.invokeMethodAsync('OnSystemThemeChanged', isDark);
        };

        media.addEventListener('change', handler);
        window.familyHubTheme._media = media;
        window.familyHubTheme._handler = handler;
    }
};

// Apply on first load before Blazor hydrates
(function () {
    const isDark = window.familyHubTheme.resolve();
    window.familyHubTheme.applyDocumentTheme(isDark);
})();

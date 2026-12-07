/* Vira appearance preferences - browser-local by design (no database migration). */
(function () {
    "use strict";

    var keys = {
        mode: "vira.theme.mode",
        navbar: "vira.theme.navbar",
        sidebar: "vira.theme.sidebar",
        accent: "vira.theme.accent"
    };

    var accents = {
        blue: ["#007bff", "0, 123, 255"],
        purple: ["#6f42c1", "111, 66, 193"],
        teal: ["#20c997", "32, 201, 151"],
        green: ["#28a745", "40, 167, 69"],
        orange: ["#fd7e14", "253, 126, 20"],
        red: ["#dc3545", "220, 53, 69"]
    };

    var navbarOptions = {
        default: ["navbar-white", "navbar-light"],
        white: ["navbar-white", "navbar-light"],
        dark: ["bg-dark", "navbar-dark"],
        primary: ["bg-primary", "navbar-dark"],
        secondary: ["bg-secondary", "navbar-dark"],
        success: ["bg-success", "navbar-dark"],
        info: ["bg-info", "navbar-dark"],
        warning: ["bg-warning", "navbar-light"],
        danger: ["bg-danger", "navbar-dark"],
        light: ["bg-light", "navbar-light"]
    };

    var sidebarOptions = [
        "sidebar-dark-primary", "sidebar-dark-secondary", "sidebar-dark-success",
        "sidebar-dark-info", "sidebar-dark-warning", "sidebar-dark-danger",
        "sidebar-dark-light", "sidebar-dark-dark",
        "sidebar-light-primary", "sidebar-light-secondary", "sidebar-light-success",
        "sidebar-light-info", "sidebar-light-warning", "sidebar-light-danger",
        "sidebar-light-light", "sidebar-light-dark"
    ];

    function read(key, fallback) {
        try { return localStorage.getItem(key) || fallback; }
        catch (_) { return fallback; }
    }

    function write(key, value) {
        try { localStorage.setItem(key, value); } catch (_) { }
    }

    function applyNavbar(value, dark) {
        var navbar = document.querySelector(".main-header.navbar");
        if (!navbar) return;

        Object.keys(navbarOptions).forEach(function (name) {
            navbarOptions[name].forEach(function (cls) { navbar.classList.remove(cls); });
        });

        var selected = navbarOptions[value] || navbarOptions.default;
        if (value === "default" && dark) selected = navbarOptions.dark;
        selected.forEach(function (cls) { navbar.classList.add(cls); });
    }

    function applySidebar(value, dark) {
        var sidebar = document.querySelector(".main-sidebar");
        if (!sidebar) return;

        sidebarOptions.forEach(function (cls) { sidebar.classList.remove(cls); });
        var selected = value || "sidebar-dark-primary";
        if (dark && selected.indexOf("sidebar-light-") === 0) selected = "sidebar-dark-primary";
        sidebar.classList.add(selected);
    }

    function applyAccent(value) {
        var selected = accents[value] || accents.blue;
        document.documentElement.style.setProperty("--vira-accent", selected[0]);
        document.documentElement.style.setProperty("--vira-accent-rgb", selected[1]);
    }

    function updateGridElement(element, dark) {
        if (!element || !element.classList) return;
        if (element.classList.contains("ag-theme-alpine") || element.classList.contains("ag-theme-alpine-dark")) {
            element.classList.toggle("ag-theme-alpine-dark", dark);
            element.classList.toggle("ag-theme-alpine", !dark);
        }
    }

    function updateGrids(dark) {
        document.querySelectorAll(".ag-theme-alpine, .ag-theme-alpine-dark").forEach(function (grid) {
            updateGridElement(grid, dark);
        });
    }

    function applyAll() {
        var dark = document.documentElement.getAttribute("data-vira-theme") === "dark";
        var navbar = read(keys.navbar, "default");
        var sidebar = read(keys.sidebar, "sidebar-dark-primary");
        var accent = read(keys.accent, "blue");

        document.body.classList.toggle("dark-mode", dark);
        applyNavbar(navbar, dark);
        applySidebar(sidebar, dark);
        applyAccent(accent);
        updateGrids(dark);

        var toggle = document.getElementById("themeModeToggle");
        if (toggle) {
            toggle.setAttribute("aria-pressed", dark ? "true" : "false");
            toggle.innerHTML = dark
                ? '<i class="fa fa-sun" aria-hidden="true"></i><span class="sr-only">فعال‌سازی حالت روشن</span>'
                : '<i class="fa fa-moon" aria-hidden="true"></i><span class="sr-only">فعال‌سازی حالت تاریک</span>';
            toggle.title = dark ? "فعال‌سازی حالت روشن" : "فعال‌سازی حالت تاریک";
        }

        var navbarSelect = document.getElementById("themeNavbarSelect");
        var sidebarSelect = document.getElementById("themeSidebarSelect");
        var accentSelect = document.getElementById("themeAccentSelect");
        if (navbarSelect) navbarSelect.value = navbar;
        if (sidebarSelect) sidebarSelect.value = sidebar;
        if (accentSelect) accentSelect.value = accent;
    }

    // Apply the stored mode before the first paint where possible.
    var initialMode = read(keys.mode, "light");
    document.documentElement.setAttribute("data-vira-theme", initialMode === "dark" ? "dark" : "light");

    document.addEventListener("DOMContentLoaded", function () {
        applyAll();

        var toggle = document.getElementById("themeModeToggle");
        if (toggle) {
            toggle.addEventListener("click", function () {
                var next = document.documentElement.getAttribute("data-vira-theme") === "dark" ? "light" : "dark";
                document.documentElement.setAttribute("data-vira-theme", next);
                write(keys.mode, next);
                applyAll();
            });
        }

        var settingsToggle = document.getElementById("themeSettingsToggle");
        var settingsPanel = document.getElementById("themeSettingsPanel");
        var settingsClose = document.getElementById("themeSettingsClose");

        function positionSettingsPanel() {
            if (!settingsToggle || !settingsPanel || settingsPanel.hidden) return;

            var triggerRect = settingsToggle.getBoundingClientRect();
            var panelWidth = Math.min(320, window.innerWidth - 24);
            var maxRight = Math.max(12, window.innerWidth - panelWidth - 12);
            var right = Math.min(Math.max(12, window.innerWidth - triggerRect.right), maxRight);

            settingsPanel.style.width = panelWidth + "px";
            settingsPanel.style.right = right + "px";
            settingsPanel.style.left = "auto";

            var panelHeight = settingsPanel.offsetHeight;
            var top = triggerRect.bottom + 8;
            if (top + panelHeight > window.innerHeight - 12) {
                top = Math.max(12, triggerRect.top - panelHeight - 8);
            }
            settingsPanel.style.top = top + "px";
        }

        function closeSettingsPanel() {
            if (!settingsPanel || !settingsToggle) return;
            settingsPanel.hidden = true;
            settingsToggle.setAttribute("aria-expanded", "false");
        }

        if (settingsToggle && settingsPanel) {
            settingsToggle.addEventListener("click", function (event) {
                event.preventDefault();
                event.stopPropagation();

                if (!settingsPanel.hidden) {
                    closeSettingsPanel();
                    return;
                }

                settingsPanel.hidden = false;
                settingsToggle.setAttribute("aria-expanded", "true");
                positionSettingsPanel();
            });

            settingsPanel.addEventListener("click", function (event) {
                event.stopPropagation();
            });

            document.addEventListener("click", function (event) {
                if (settingsPanel.hidden) return;
                if (settingsPanel.contains(event.target) || settingsToggle.contains(event.target)) return;
                closeSettingsPanel();
            });

            if (settingsClose) {
                settingsClose.addEventListener("click", function (event) {
                    event.preventDefault();
                    closeSettingsPanel();
                });
            }

            document.addEventListener("keydown", function (event) {
                if (event.key === "Escape") closeSettingsPanel();
            });

            window.addEventListener("resize", positionSettingsPanel);
        }

        [
            ["themeNavbarSelect", keys.navbar],
            ["themeSidebarSelect", keys.sidebar],
            ["themeAccentSelect", keys.accent]
        ].forEach(function (pair) {
            var control = document.getElementById(pair[0]);
            if (!control) return;
            control.addEventListener("change", function () {
                write(pair[1], control.value);
                applyAll();
            });
        });

        // Grids created after page load inherit the currently selected color mode.
        if (window.MutationObserver) {
            var observer = new MutationObserver(function (records) {
                var dark = document.documentElement.getAttribute("data-vira-theme") === "dark";
                records.forEach(function (record) {
                    record.addedNodes.forEach(function (node) {
                        if (node.nodeType !== 1) return;
                        updateGridElement(node, dark);
                        if (node.querySelectorAll) {
                            node.querySelectorAll(".ag-theme-alpine, .ag-theme-alpine-dark").forEach(function (grid) {
                                updateGridElement(grid, dark);
                            });
                        }
                    });
                });
            });
            observer.observe(document.body, { childList: true, subtree: true });
        }
    });
})();

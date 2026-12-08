/* Vira appearance preferences - browser-local by design (no database migration). */
(function () {
    "use strict";

    var keys = {
        mode: "vira.theme.mode",
        navbar: "vira.theme.navbar",
        sidebar: "vira.theme.sidebar",
        navbarBorder: "vira.theme.navbar-border"
    };

    // Navbar color is selected independently from the light/dark mode.
    // The mode toggle controls the navbar's light/dark treatment; the color
    // selector only controls its background color.
    var navbarColors = {
        default: null,
        primary: "bg-primary",
        secondary: "bg-secondary",
        success: "bg-success",
        info: "bg-info",
        warning: "bg-warning",
        danger: "bg-danger"
    };
    var legacyNavbarClasses = [
        "navbar-white", "navbar-light", "navbar-dark",
        "bg-dark", "bg-primary", "bg-secondary", "bg-success",
        "bg-info", "bg-warning", "bg-danger", "bg-light"
    ];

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

        legacyNavbarClasses.forEach(function (cls) { navbar.classList.remove(cls); });

        // Older saved values "white", "dark" and "light" now follow the
        // separately selected appearance mode instead of forcing a mode.
        var selectedColor = navbarColors[value];
        if (selectedColor) navbar.classList.add(selectedColor);
        else navbar.classList.add(dark ? "bg-dark" : "bg-light");

        navbar.classList.add(dark ? "navbar-dark" : "navbar-light");
    }

    function applySidebar(value) {
        var sidebar = document.querySelector(".main-sidebar");
        if (!sidebar) return;

        sidebarOptions.forEach(function (cls) { sidebar.classList.remove(cls); });
        var selected = sidebarOptions.indexOf(value) >= 0 ? value : "sidebar-dark-primary";
        sidebar.classList.add(selected);
        sidebar.setAttribute("data-vira-sidebar-theme", selected);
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

        document.body.classList.toggle("dark-mode", dark);
        applyNavbar(navbar, dark);
        var navbarElement = document.querySelector(".main-header.navbar");
        var navbarBorder = read(keys.navbarBorder, "true") !== "false";
        if (navbarElement) navbarElement.classList.toggle("navbar-border", navbarBorder);
        applySidebar(sidebar);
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
        if (navbarSelect) navbarSelect.value = navbar;
        if (sidebarSelect) sidebarSelect.value = sidebar;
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

        // The AdminLTE control-sidebar widget owns opening/closing and positioning.
        // Keep this script responsible only for applying and persisting appearance choices.

        [
            ["themeNavbarSelect", keys.navbar],
            ["themeSidebarSelect", keys.sidebar]
        ].forEach(function (pair) {
            var control = document.getElementById(pair[0]);
            if (!control) return;
            control.addEventListener("change", function () {
                write(pair[1], control.value);
                applyAll();
            });
        });

        var navbarBorderToggle = document.getElementById("themeNavbarBorder");
        if (navbarBorderToggle) {
            navbarBorderToggle.checked = read(keys.navbarBorder, "true") !== "false";
            navbarBorderToggle.addEventListener("change", function () {
                write(keys.navbarBorder, navbarBorderToggle.checked ? "true" : "false");
                applyAll();
            });
        }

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

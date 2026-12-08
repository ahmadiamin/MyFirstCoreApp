/* Vira appearance preferences - browser-local by design (no database migration). */
(function () {
    "use strict";

    var keys = {
        mode: "vira.theme.mode",
        navbar: "vira.theme.navbar",
        sidebar: "vira.theme.sidebar",
        brand: "vira.theme.brand",
        brandText: "vira.theme.brand-text",
        navbarBorder: "vira.theme.navbar-border"
    };

    var defaults = {
        navbar: "#f8f9fa",
        sidebar: "#343a40",
        brand: "#343a40",
        brandText: "#ffffff"
    };

    var legacyNavbarClasses = [
        "navbar-white", "navbar-light", "navbar-dark",
        "bg-dark", "bg-primary", "bg-secondary", "bg-success",
        "bg-info", "bg-warning", "bg-danger", "bg-light"
    ];

    function read(key, fallback) {
        try { return localStorage.getItem(key) || fallback; }
        catch (_) { return fallback; }
    }

    function write(key, value) {
        try { localStorage.setItem(key, value); } catch (_) { }
    }

    function isLightColor(hex) {
        var value = String(hex || "").replace("#", "");
        if (value.length !== 6) return false;
        var r = parseInt(value.substring(0, 2), 16);
        var g = parseInt(value.substring(2, 4), 16);
        var b = parseInt(value.substring(4, 6), 16);
        return (r * 299 + g * 587 + b * 114) / 1000 >= 155;
    }

    function applyColor(element, color, foreground) {
        if (!element) return;
        element.style.setProperty("background-color", color, "important");
        if (foreground) {
            element.style.setProperty("color", foreground, "important");
        }
    }

    function applyNavbar(color, dark) {
        var navbar = document.querySelector(".main-header.navbar");
        if (!navbar) return;
        legacyNavbarClasses.forEach(function (cls) { navbar.classList.remove(cls); });
        navbar.classList.add(isLightColor(color) ? "navbar-light" : "navbar-dark");
        applyColor(navbar, color, isLightColor(color) ? "#343a40" : "#ffffff");
    }

    function applySidebar(color) {
        var sidebar = document.querySelector(".main-sidebar");
        if (!sidebar) return;
        var light = isLightColor(color);
        sidebar.style.setProperty("background-color", color, "important");
        sidebar.style.setProperty("color", light ? "#343a40" : "#c2c7d0", "important");
        sidebar.setAttribute("data-vira-sidebar-color", color);
        sidebar.querySelectorAll(".sidebar, .nav-sidebar, .brand-link").forEach(function (el) {
            el.style.setProperty("background-color", color, "important");
            el.style.setProperty("color", light ? "#343a40" : "#c2c7d0", "important");
        });
        sidebar.querySelectorAll(".nav-sidebar .nav-link, .brand-link, .brand-link .brand-text, .brand-link .brand-image").forEach(function (el) {
            el.style.setProperty("color", light ? "#343a40" : "#c2c7d0", "important");
        });
    }

    function applyBrand(background, foreground) {
        var brand = document.querySelector(".main-sidebar .brand-link");
        if (!brand) return;
        applyColor(brand, background, foreground);
        brand.querySelectorAll(".brand-text, .brand-image").forEach(function (el) {
            el.style.setProperty("color", foreground, "important");
        });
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
        var colors = {
            navbar: read(keys.navbar, defaults.navbar),
            sidebar: read(keys.sidebar, defaults.sidebar),
            brand: read(keys.brand, defaults.brand),
            brandText: read(keys.brandText, defaults.brandText)
        };

        document.body.classList.toggle("dark-mode", dark);
        applyNavbar(colors.navbar, dark);
        applySidebar(colors.sidebar);
        applyBrand(colors.brand, colors.brandText);

        var navbarElement = document.querySelector(".main-header.navbar");
        var navbarBorder = read(keys.navbarBorder, "true") !== "false";
        if (navbarElement) navbarElement.classList.toggle("navbar-border", navbarBorder);
        updateGrids(dark);

        var quickAccessToggle = document.getElementById("quickAccessToggle");
        var quickAccessPanel = document.getElementById("quickAccessPanel");
        var quickAccessClose = document.getElementById("quickAccessClose");

        function setQuickAccessOpen(open) {
            if (!quickAccessPanel || !quickAccessToggle) return;
            quickAccessPanel.classList.toggle("control-sidebar-slide-open", open);
            quickAccessPanel.setAttribute("aria-hidden", open ? "false" : "true");
            quickAccessToggle.setAttribute("aria-expanded", open ? "true" : "false");
            document.body.classList.toggle("quick-access-open", open);
        }

        if (quickAccessToggle) {
            quickAccessToggle.addEventListener("click", function (event) {
                event.preventDefault();
                setQuickAccessOpen(!quickAccessPanel.classList.contains("control-sidebar-slide-open"));
            });
        }
        if (quickAccessClose) {
            quickAccessClose.addEventListener("click", function () { setQuickAccessOpen(false); });
        }
        document.addEventListener("keydown", function (event) {
            if (event.key === "Escape") setQuickAccessOpen(false);
        });

        var toggle = document.getElementById("themeModeToggle");
        if (toggle) {
            toggle.setAttribute("aria-pressed", dark ? "true" : "false");
            toggle.innerHTML = dark
                ? '<i class="fa fa-sun" aria-hidden="true"></i><span class="sr-only">فعال‌سازی حالت روشن</span>'
                : '<i class="fa fa-moon" aria-hidden="true"></i><span class="sr-only">فعال‌سازی حالت تاریک</span>';
            toggle.title = dark ? "فعال‌سازی حالت روشن" : "فعال‌سازی حالت تاریک";
        }

        document.querySelectorAll("[data-theme-palette][data-color]").forEach(function (button) {
            var key = button.getAttribute("data-theme-palette");
            button.setAttribute("aria-pressed", colors[key] === button.getAttribute("data-color") ? "true" : "false");
        });
    }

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

        document.querySelectorAll("[data-theme-palette][data-color]").forEach(function (button) {
            button.addEventListener("click", function () {
                var palette = button.getAttribute("data-theme-palette");
                var color = button.getAttribute("data-color");
                var key = keys[palette];
                if (!key || !/^#[0-9a-f]{6}$/i.test(color)) return;
                write(key, color);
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
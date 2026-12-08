// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

document.addEventListener("DOMContentLoaded", function () {

    const toggle = document.getElementById("sidebarToggle");

    if (!toggle)
        return;

    toggle.addEventListener("click", function () {

        document.body.classList.toggle(
            "sidebar-collapsed");

    });

});

// فعال‌سازی آیتم جاری، باز نگه داشتن منوی والد و جستجوی زنده منوها
document.addEventListener("DOMContentLoaded", function () {
    const input = document.getElementById("menuSearchInput");
    const clearButton = document.getElementById("clearMenuSearch");
    const menu = document.querySelector(".nav-sidebar");
    const sidebar = document.querySelector(".main-sidebar");

    if (!menu) return;

    const normalize = value => (value || "")
        .toLocaleLowerCase("fa-IR")
        .replace(/[يى]/g, "ی")
        .replace(/ك/g, "ک")
        .replace(/\s+/g, " ")
        .trim();

    const normalizePath = value => {
        try {
            const path = new URL(value, window.location.origin).pathname;
            return decodeURI(path).replace(/\/+$/, "").toLowerCase() || "/";
        } catch {
            return "";
        }
    };

    // تشخیص صفحه جاری از روی URL لینک‌ها؛ بنابراین بعد از هر بار بارگذاری
    // صفحه، آیتم فعال و منوی والد آن دوباره باز می‌شوند.
    const currentPath = normalizePath(window.location.pathname);
    menu.querySelectorAll('a.nav-link[href]').forEach(link => {
        const href = link.getAttribute("href");
        if (!href || href === "#" || href.startsWith("javascript:")) return;

        if (normalizePath(href) === currentPath) {
            link.classList.add("active");
            link.setAttribute("aria-current", "page");

            const parentTree = link.closest(".nav-treeview");
            if (parentTree) {
                const parentItem = parentTree.closest(".has-treeview");
                if (parentItem) {
                    parentItem.classList.add("menu-open");
                    const parentLink = parentItem.querySelector(":scope > .nav-link");
                    if (parentLink) parentLink.classList.add("active");
                    parentTree.style.display = "block";
                }
            }
        }
    });

    const topItems = Array.from(menu.querySelectorAll(":scope > .nav-item"));
    const linkText = item => item.querySelector(":scope > .nav-link p")?.textContent || "";

    // وضعیت اولیه بعد از باز شدن منوی والد صفحه جاری ذخیره می‌شود.
    topItems.forEach(item => {
        if (item.classList.contains("has-treeview")) {
            item.dataset.menuSearchWasOpen = item.classList.contains("menu-open") ? "true" : "false";
        }
    });

    let emptyMessage = menu.querySelector(":scope > .menu-search-empty");
    if (!emptyMessage) {
        emptyMessage = document.createElement("li");
        emptyMessage.className = "menu-search-empty";
        emptyMessage.textContent = "منویی با این عنوان پیدا نشد.";
        emptyMessage.hidden = true;
        menu.appendChild(emptyMessage);
    }

    function openMobileSidebar() {
        if (window.matchMedia("(max-width: 991.98px)").matches) {
            // در AdminLTE 3 این کلاس سایدبار موبایل را به‌صورت overlay باز می‌کند.
            document.body.classList.add("sidebar-open");
            document.body.classList.remove("sidebar-collapse");
            if (sidebar) sidebar.classList.add("sidebar-focused-by-search");
        }
    }

    function filterMenus() {
        if (!input) return;

        const query = normalize(input.value);
        const searching = query.length > 0;
        let visibleCount = 0;

        if (searching) openMobileSidebar();

        topItems.forEach(item => {
            const parentMatch = normalize(linkText(item)).includes(query);
            const tree = item.querySelector(":scope > .nav-treeview");
            const children = tree
                ? Array.from(tree.querySelectorAll(":scope > .nav-item"))
                : [];

            if (!children.length) {
                item.hidden = searching && !parentMatch;
                if (!item.hidden) visibleCount++;
                return;
            }

            let hasVisibleChild = false;
            children.forEach(child => {
                const matches = !searching ||
                    parentMatch ||
                    normalize(linkText(child)).includes(query);

                child.hidden = !matches;
                if (matches) {
                    hasVisibleChild = true;
                    visibleCount++;
                }
            });

            item.hidden = searching && !parentMatch && !hasVisibleChild;

            if (searching && !item.hidden) {
                item.classList.add("menu-open");
                if (tree) tree.style.display = "block";
            } else if (!searching) {
                item.classList.toggle("menu-open", item.dataset.menuSearchWasOpen === "true");
                if (tree) tree.style.removeProperty("display");
                children.forEach(child => { child.hidden = false; });
            }
        });

        emptyMessage.hidden = !searching || visibleCount > 0;
        if (clearButton) clearButton.hidden = !searching;
    }

    const searchForm = document.getElementById("menuSearchForm");
    if (searchForm) {
        searchForm.addEventListener("submit", function (event) {
            event.preventDefault();
            if (input) filterMenus();
        });
    }

    if (input && clearButton) {
        input.addEventListener("focus", function () {
            if (input.value.trim()) openMobileSidebar();
        });

        input.addEventListener("input", filterMenus);
        clearButton.addEventListener("click", function () {
            input.value = "";
            filterMenus();
            input.focus();
        });
    }

    // در صورت بازگشت مرورگر به صفحه‌ای که قبلاً جستجو شده، وضعیت فیلتر نیز اعمال شود.
    if (input && input.value.trim()) filterMenus();
});

/* ============================================
   InputMask Global Handler
   ============================================ */
$(document).ready(function () {
    // فعال‌سازی data-mask ها
    $('[data-mask]').inputmask();

    // 🆕 مبلغ با کاما (روش دستی)
    function formatMoney(value) {
        if (value === null || value === undefined) return '';
        // تبدیل به رشته
        value = value.toString();
        // حذف هر چیزی غیر از عدد و منفی
        var num = value.replace(/[^0-9-]/g, '');
        if (num === '' || num === '-') return num;
        // جدا کردن سه‌رقمی
        return num.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    }

    // 🆕 فرمت کردن مقدار اولیه (موقع بارگذاری صفحه)
    $('.input-mask-money').each(function () {
        var val = $(this).val();
        if (val) {
            $(this).val(formatMoney(val));
        }
    });

    // فرمت کردن موقع تایپ
    $(document).on('input', '.input-mask-money', function () {
        var cursorPos = this.selectionStart;
        var oldValue = this.value;
        var newValue = formatMoney(oldValue);

        if (oldValue !== newValue) {
            this.value = newValue;
            // تنظیم مکان کرسر
            var diff = newValue.length - oldValue.length;
            this.setCursorPosition
                ? this.setSelectionRange(cursorPos + diff, cursorPos + diff)
                : null;
        }
    });

    // 🆕 موقع submit، کاماها رو حذف کن
    $(document).on('submit', 'form', function () {
        $(this).find('.input-mask-money').each(function () {
            var val = $(this).val();
            if (val) {
                $(this).val(val.replace(/,/g, ''));
            }
        });
    });

    // موبایل (0912-345-6789)
    $('.input-mask-mobile').inputmask({
        mask: '0999-999-9999',
        placeholder: '',
        clearIncomplete: false,
        showMaskOnHover: false
    });

    // تلفن ثابت (021-12345678)
    $('.input-mask-phone').inputmask({
        mask: '099-99999999',
        placeholder: '',
        clearIncomplete: false,
        showMaskOnHover: false
    });

    // کد پستی (12345-67890)
    $('.input-mask-postal-code').inputmask({
        mask: '99999-99999',
        placeholder: '',
        clearIncomplete: false,
        showMaskOnHover: false
    });

    // کد ملی (10 رقم)
    $('.input-mask-national-id').inputmask({
        mask: '9999999999',
        placeholder: '',
        clearIncomplete: false,
        showMaskOnHover: false
    });

    // کد اقتصادی (14 رقم)
    $('.input-mask-economic-code').inputmask({
        mask: '99999999999999',
        placeholder: '',
        clearIncomplete: false,
        showMaskOnHover: false
    });
});

/* ============================================
   اعداد فارسی
   ============================================ */

// تبدیل اعداد لاتین به فارسی
function toPersianNumber(input) {
    if (input === null || input === undefined) return '';
    const persianDigits = '۰۱۲۳۴۵۶۷۸۹';
    return input.toString().replace(/\d/g, d => persianDigits[d]);
}

// تبدیل اعداد فارسی به لاتین
function toEnglishNumber(input) {
    if (input === null || input === undefined) return '';
    return input.toString()
        .replace(/[۰-۹]/g, d => '۰۱۲۳۴۵۶۷۸۹'.indexOf(d))
        .replace(/[٠-٩]/g, d => '٠١٢٣٤٥٦٧٨٩'.indexOf(d));
}

// فرمت تعداد کالاهای دارای مقدار اعشاری؛ نقطه و بخش اعشاری را هنگام تایپ حفظ می‌کند.
function formatDecimalQuantity(value) {
    if (value === null || value === undefined || value === '') return '';

    let english = toEnglishNumber(value.toString())
        .replace(/[٫٬]/g, '.')
        .replace(/[^0-9.]/g, '');

    const firstDot = english.indexOf('.');
    if (firstDot !== -1) {
        english = english.slice(0, firstDot + 1) + english.slice(firstDot + 1).replace(/\./g, '');
    }

    return toPersianNumber(english);
}

// 🆕 فرمت عدد بدون کاما (برای SortOrder, TaxRate)
function formatNumberSimple(value) {
    if (value === null || value === undefined || value === '') return '';

    let english = toEnglishNumber(value.toString());
    english = english.replace(/[^0-9.-]/g, '');

    if (english === '' || english === '-') return english;

    // 🆕 فقط بخش صحیح
    const parts = english.split('.');
    const integerPart = parts[0];

    return toPersianNumber(integerPart);
}

// 🆕 فرمت عدد با کاما (برای مبالغ)
function formatNumberWithComma(value) {
    if (value === null || value === undefined || value === '') return '';

    let english = toEnglishNumber(value.toString());
    english = english.replace(/[^0-9.-]/g, '');

    if (english === '' || english === '-') return english;

    // 🆕 حذف اعشار
    const num = Math.floor(parseFloat(english));
    if (isNaN(num)) return '';

    const formatted = num.toString().replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    return toPersianNumber(formatted);
}

// تبدیل مقدار نمایشی به مقدار ارسالی
function normalizeNumber(value, preserveDecimal = false) {
    if (value === null || value === undefined) return '';
    let english = toEnglishNumber(value.toString()).replace(/[٫٬]/g, '.');
    english = english.replace(/[^0-9.-]/g, '');

    if (preserveDecimal) return english;

    // 🆕 فقط بخش صحیح برای فیلدهای عدد صحیح
    const parts = english.split('.');
    return parts[0] || '';
}

$(document).ready(function () {

    // ---------- تابع sync ----------
    function syncDisplayToHidden($displayInput) {
        const targetId = $displayInput.data('target');
        if (!targetId) return;

        const displayVal = $displayInput.val();
        const preserveDecimal = $displayInput.hasClass('quantity-input') &&
            $displayInput.attr('data-is-decimal-quantity') === 'true';
        const hiddenVal = normalizeNumber(displayVal, preserveDecimal);

        $('#' + targetId).val(hiddenVal);
    }

    // ---------- فرمت اولیه ----------
    $('input.persian-number').each(function () {
        const $input = $(this);
        const targetId = $input.data('target');
        const val = $input.val();

        let initialVal = val;
        if (targetId) {
            const hiddenVal = $('#' + targetId).val();
            if (hiddenVal) {
                initialVal = hiddenVal;
            }
        }

        if (initialVal) {
            // 🆕 اگه کلاس persian-number-comma داره، با کاما
            if ($input.hasClass('quantity-input') &&
                $input.attr('data-is-decimal-quantity') === 'true') {
                $input.val(formatDecimalQuantity(initialVal));
            } else if ($input.hasClass('persian-number-comma')) {
                $input.val(formatNumberWithComma(initialVal));
            } else {
                $input.val(formatNumberSimple(initialVal));
            }
            syncDisplayToHidden($input);
        }
    });

    // ---------- sync موقع تایپ ----------
    $(document).on('input', 'input.persian-number', function () {
        const $input = $(this);
        const cursorPos = this.selectionStart;
        const oldVal = $input.val();

        // 🆕 انتخاب تابع فرمت بر اساس کلاس
        let newVal;
        if ($input.hasClass('quantity-input') &&
            $input.attr('data-is-decimal-quantity') === 'true') {
            newVal = formatDecimalQuantity(oldVal);
        } else if ($input.hasClass('persian-number-comma')) {
            newVal = formatNumberWithComma(oldVal);
        } else {
            newVal = formatNumberSimple(oldVal);
        }

        if (oldVal !== newVal) {
            $input.val(newVal);
            const diff = newVal.length - oldVal.length;
            this.setSelectionRange(cursorPos + diff, cursorPos + diff);
        }

        syncDisplayToHidden($input);
    });

});

// راه‌اندازی Persian Date Picker
$(document).ready(function () {
    if ($.fn.persianDatepicker) {
        $('.persian-date-picker').persianDatepicker({
            format: 'YYYY/MM/DD',
            initialValue: true,
            autoClose: true,
            observer: true,
            calendar: {
                persian: {
                    locale: 'fa',
                    showHint: true,
                    leapYearMode: 'algorithmic'
                }
            }
        });
    }
});


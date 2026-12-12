using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Infrastructure.Accounting;

/// <summary>
/// الگوی پایه حسابداری برگرفته از فایل ساختار کدینگ ارسالی.
/// کدها و عناوین این کلاس داده‌های الگو هستند و برای هر Tenant جداگانه ثبت می‌شوند.
/// </summary>
public static class AccountChartTemplate
{
    public const string CategoryCodePrefix = "CHART-GROUP-";

    public sealed record Node(
        string Code,
        string Name,
        int LevelNumber,
        string? ParentCode,
        AccountNature Nature);

    private static readonly IReadOnlyList<Node> TemplateNodes = new List<Node>
    {
        // گروه‌ها
        new("1", "دارایی‌های جاری", 1, null, AccountNature.Debit),
        new("2", "دارایی‌های غیرجاری", 1, null, AccountNature.Debit),
        new("3", "بدهی‌های جاری", 1, null, AccountNature.Credit),
        new("4", "بدهی‌های بلندمدت (غیرجاری)", 1, null, AccountNature.Credit),
        new("5", "حقوق صاحبان سهام", 1, null, AccountNature.Credit),
        new("6", "درآمدها", 1, null, AccountNature.Credit),
        new("7", "بهای تمام‌شده کالای فروش‌رفته و خدمات ارائه‌شده", 1, null, AccountNature.Debit),
        new("8", "هزینه‌ها", 1, null, AccountNature.Debit),
        new("9", "حساب‌های انتظامی و کنترلی", 1, null, AccountNature.Neutral),

        // حساب‌های کل
        new("101", "موجودی نقد و بانک", 2, "1", AccountNature.Debit),
        new("102", "سرمایه‌گذاری کوتاه‌مدت", 2, "1", AccountNature.Debit),
        new("103", "حساب‌ها و اسناد دریافتنی تجاری", 2, "1", AccountNature.Debit),
        new("104", "سایر حساب‌ها و اسناد دریافتنی", 2, "1", AccountNature.Debit),
        new("105", "موجودی مواد و کالا", 2, "1", AccountNature.Debit),
        new("106", "سفارشات و پیش‌پرداخت‌ها", 2, "1", AccountNature.Debit),
        new("107", "سپرده‌های ما نزد دیگران", 2, "1", AccountNature.Debit),

        new("201", "دارایی‌های ثابت مشهود", 2, "2", AccountNature.Debit),
        new("204", "دارایی‌های نامشهود", 2, "2", AccountNature.Debit),
        new("299", "سایر دارایی‌ها", 2, "2", AccountNature.Debit),

        new("301", "حساب‌ها و اسناد پرداختنی تجاری", 2, "3", AccountNature.Credit),
        new("302", "سایر حساب‌ها و اسناد پرداختنی", 2, "3", AccountNature.Credit),
        new("303", "ذخیره مالیات", 2, "3", AccountNature.Credit),
        new("304", "سود سهام پرداختنی", 2, "3", AccountNature.Credit),
        new("305", "سپرده‌های پرداختنی", 2, "3", AccountNature.Credit),
        new("306", "سفارشات و پیش‌دریافت‌ها", 2, "3", AccountNature.Credit),
        new("307", "تسهیلات مالی کوتاه‌مدت دریافتی", 2, "3", AccountNature.Credit),
        new("308", "ذخایر", 2, "3", AccountNature.Credit),

        new("401", "حساب‌ها و اسناد پرداختنی بلندمدت", 2, "4", AccountNature.Credit),
        new("402", "سایر حساب‌ها و اسناد پرداختنی بلندمدت", 2, "4", AccountNature.Credit),
        new("403", "تسهیلات مالی بلندمدت دریافتی", 2, "4", AccountNature.Credit),
        new("404", "ذخیره مزایای پایان خدمت کارکنان", 2, "4", AccountNature.Credit),
        new("405", "درآمدهای انتقالی به دوره‌های آتی", 2, "4", AccountNature.Credit),

        new("501", "سرمایه پرداخت‌شده", 2, "5", AccountNature.Credit),
        new("502", "اندوخته قانونی", 2, "5", AccountNature.Credit),
        new("503", "سایر اندوخته‌ها", 2, "5", AccountNature.Credit),
        new("504", "مازاد تجدید ارزیابی دارایی‌های ثابت مشهود", 2, "5", AccountNature.Credit),
        new("505", "سود (زیان) انباشته", 2, "5", AccountNature.Credit),

        new("601", "فروش", 2, "6", AccountNature.Credit),
        new("602", "درآمد حاصل از ارائه خدمات", 2, "6", AccountNature.Credit),
        new("603", "سایر درآمدهای عملیاتی", 2, "6", AccountNature.Credit),
        new("604", "سایر درآمدهای غیرعملیاتی", 2, "6", AccountNature.Credit),

        new("701", "بهای تمام‌شده کالای فروش‌رفته داخلی", 2, "7", AccountNature.Debit),
        new("702", "بهای تمام‌شده کالای فروش‌رفته خارجی", 2, "7", AccountNature.Debit),
        new("703", "بهای تمام‌شده خدمات ارائه‌شده", 2, "7", AccountNature.Debit),

        new("801", "هزینه حقوق و دستمزد کارکنان غیرتولیدی", 2, "8", AccountNature.Debit),
        new("802", "هزینه‌های عملیاتی", 2, "8", AccountNature.Debit),
        new("803", "سایر هزینه‌های عملیاتی", 2, "8", AccountNature.Debit),
        new("804", "هزینه‌های مالی", 2, "8", AccountNature.Debit),
        new("805", "هزینه‌های غیرمالی", 2, "8", AccountNature.Debit),

        new("901", "حساب‌های انتظامی", 2, "9", AccountNature.Neutral),
        new("902", "طرف حساب‌های انتظامی", 2, "9", AccountNature.Neutral),
        new("903", "تراز افتتاحیه", 2, "9", AccountNature.Neutral),
        new("904", "تراز اختتامیه", 2, "9", AccountNature.Neutral),

        // نمونه‌های معین سطح اول
        new("10101", "موجودی نزد بانک‌ها", 3, "101", AccountNature.Debit),
        new("10102", "موجودی صندوق", 3, "101", AccountNature.Debit),
        new("1010201", "ریالی", 4, "10102", AccountNature.Debit),
        new("10301", "اسناد دریافتنی تجاری", 3, "103", AccountNature.Debit),
        new("10302", "حساب‌های دریافتنی تجاری", 3, "103", AccountNature.Debit),
        new("10401", "وام‌های پرداختی و مطالبات غیرتجاری", 3, "104", AccountNature.Debit),
        new("506", "حساب جاری مالک", 2, "5", AccountNature.Neutral),
        new("80201", "خرید کالا", 3, "802", AccountNature.Debit),
        new("80202", "هزینه خودرو", 3, "802", AccountNature.Debit),
        new("80203", "برگشت از خرید", 3, "802", AccountNature.Credit),
        new("80204", "تخفیفات خرید", 3, "802", AccountNature.Credit),
        new("80205", "هزینه سوخت و انرژی", 3, "802", AccountNature.Debit),
        new("80206", "هزینه حمل و نقل", 3, "802", AccountNature.Debit),
        new("80207", "هزینه مواد غذایی و خواربار", 3, "802", AccountNature.Debit),
        new("80210", "هزینه میوه", 3, "802", AccountNature.Debit),
        new("80211", "هزینه نان", 3, "802", AccountNature.Debit),
        new("80212", "هزینه‌های عمومی و متفرقه", 3, "802", AccountNature.Debit),
        new("80213", "هزینه‌های درمان و پزشکی", 3, "802", AccountNature.Debit),
        new("80208", "هزینه پذیرایی و رستوران", 3, "802", AccountNature.Debit),
        new("80209", "هزینه آب، برق، گاز و ارتباطات", 3, "802", AccountNature.Debit),
        new("80301", "هزینه هدایا و امور رفاهی", 3, "803", AccountNature.Debit),

        new("20101", "زمین", 3, "201", AccountNature.Debit),
        new("20102", "ساختمان", 3, "201", AccountNature.Debit),
        new("20103", "تأسیسات", 3, "201", AccountNature.Debit),
        new("20104", "ماشین‌آلات و تجهیزات", 3, "201", AccountNature.Debit),
        new("20105", "ابزارآلات", 3, "201", AccountNature.Debit),
        new("20106", "وسائط نقلیه", 3, "201", AccountNature.Debit),
        new("20107", "اثاثیه و منصوبات", 3, "201", AccountNature.Debit),
        new("20108", "قالب‌ها", 3, "201", AccountNature.Debit),
        new("20109", "لوازم آزمایشگاهی", 3, "201", AccountNature.Debit),
        new("20110", "دارایی‌های سرمایه‌ای موجود در انبار", 3, "201", AccountNature.Debit),

        new("30101", "اسناد پرداختنی تجاری", 3, "301", AccountNature.Credit),
        new("30102", "معلق خرید", 3, "301", AccountNature.Credit),
        new("30103", "حساب‌های پرداختنی تجاری", 3, "301", AccountNature.Credit),

        // بدهی‌های غیرتجاری و هزینه‌های ثبت‌شده اما پرداخت‌نشده
        new("30201", "قرض‌ها و وام‌های دریافتی غیر بانکی", 3, "302", AccountNature.Credit),
        new("30202", "هزینه‌های پرداختنی و تسویه‌نشده", 3, "302", AccountNature.Credit),
        new("30203", "تسهیلات بانکی شخصی مالک - کوتاه‌مدت", 3, "302", AccountNature.Credit),

        // تفکیک تسهیلات بانکی بر اساس سررسید
        new("30701", "تسهیلات بانکی کوتاه‌مدت", 3, "307", AccountNature.Credit),
        new("40301", "تسهیلات بانکی بلندمدت", 3, "403", AccountNature.Credit),

        // موجودی‌های اصلی قابل ردیابی در انبار
        new("10501", "موجودی کالای بازرگانی", 3, "105", AccountNature.Debit),
        new("10502", "موجودی مواد و ملزومات", 3, "105", AccountNature.Debit),

        // درآمد فروش و حساب‌های کاهنده آن
        new("60101", "فروش کالا", 3, "601", AccountNature.Credit),
        new("60102", "برگشت از فروش", 3, "601", AccountNature.Debit),
        new("60103", "تخفیفات فروش", 3, "601", AccountNature.Debit),

        // تفکیک هزینه‌های مالی
        new("80401", "هزینه سود تسهیلات و وام", 3, "804", AccountNature.Debit),
        new("80402", "کارمزد خدمات بانکی و انتقال وجه", 3, "804", AccountNature.Debit),
        new("80403", "جرائم و دیرکرد تسهیلات", 3, "804", AccountNature.Debit),

        new("50301", "اندوخته احتیاطی", 3, "503", AccountNature.Credit),
        new("50302", "اندوخته توسعه و تکمیل", 3, "503", AccountNature.Credit),
        new("50303", "اندوخته عمومی", 3, "503", AccountNature.Credit),
        new("50304", "اندوخته جایگزین دارایی‌ها", 3, "503", AccountNature.Credit),
        new("50305", "سایر اندوخته‌ها", 3, "503", AccountNature.Credit),

        new("70101", "بهای تمام‌شده کالای فروش‌رفته داخلی درون‌گروهی", 3, "701", AccountNature.Debit),
        new("70102", "بهای تمام‌شده کالای فروش‌رفته داخلی خارج از گروه", 3, "701", AccountNature.Debit),

        new("80101", "حقوق و دستمزد مستمر", 3, "801", AccountNature.Debit),
        new("80102", "حقوق و دستمزد غیرمستمر", 3, "801", AccountNature.Debit),

        // در متن منبع، این دو حساب زیرمجموعه کد 902 (طرف حساب‌های انتظامی) هستند.
        new("90201", "طرف حساب‌های انتظامی به نفع شرکت", 3, "902", AccountNature.Neutral),
        new("90202", "طرف حساب‌های انتظامی به عهده شرکت", 3, "902", AccountNature.Neutral),

        // نمونه‌های معین سطح دوم
        new("1010101", "ریالی", 4, "10101", AccountNature.Debit),
        new("1010102", "ارزی", 4, "10101", AccountNature.Debit),

        new("3010301", "ریالی", 4, "30103", AccountNature.Credit),
        new("3010302", "ارزی", 4, "30103", AccountNature.Credit),

        new("7010101", "مواد مستقیم", 4, "70101", AccountNature.Debit),
        new("7010102", "دستمزد مستقیم", 4, "70101", AccountNature.Debit),
        new("7010103", "سربار", 4, "70101", AccountNature.Debit),
        new("7010201", "مواد مستقیم", 4, "70102", AccountNature.Debit),
        new("7010202", "دستمزد مستقیم", 4, "70102", AccountNature.Debit),
        new("7010203", "سربار", 4, "70102", AccountNature.Debit),

        new("8010101", "حقوق پایه", 4, "80101", AccountNature.Debit),
        new("8010102", "اضافه‌کاری مستمر", 4, "80101", AccountNature.Debit),
        new("8010103", "حق جذب", 4, "80101", AccountNature.Debit),
        new("8010104", "فوق‌العاده مسکن و خوار و بار", 4, "80101", AccountNature.Debit),
        new("8010105", "حق اولاد", 4, "80101", AccountNature.Debit),
        new("8010106", "بن کارگری", 4, "80101", AccountNature.Debit),
        new("8010107", "سهم صندوق کارآموزی", 4, "80101", AccountNature.Debit),
        new("8010108", "بازخرید سنوات خدمت کارکنان", 4, "80101", AccountNature.Debit),
        new("8010109", "حق سرپرستی", 4, "80101", AccountNature.Debit),
        new("8010110", "حق سختی کار", 4, "80101", AccountNature.Debit),
        new("8010111", "ایاب و ذهاب", 4, "80101", AccountNature.Debit),
        new("8010112", "رستوران", 4, "80101", AccountNature.Debit),
        new("8010113", "حق بدی آب و هوا", 4, "80101", AccountNature.Debit),
        new("8010114", "حق تضمین", 4, "80101", AccountNature.Debit),
        new("8010115", "حق شیفت و شب‌کاری", 4, "80101", AccountNature.Debit),
        new("8010116", "حق نوبت‌کاری", 4, "80101", AccountNature.Debit),

        new("8010201", "عیدی", 4, "80102", AccountNature.Debit),
        new("8010202", "پاداش", 4, "80102", AccountNature.Debit),
        new("8010203", "پاداش بهره‌وری تولید", 4, "80102", AccountNature.Debit),
        new("8010204", "اضافه‌کاری غیرمستمر", 4, "80102", AccountNature.Debit),
        new("8010205", "مرخصی استفاده‌نشده", 4, "80102", AccountNature.Debit),
        new("8010206", "حق سفر مربوط به شغل", 4, "80102", AccountNature.Debit)
    };

    public static IReadOnlyList<Node> GetNodes() => TemplateNodes;
}

@using System.Globalization
@model MyFirstCoreApp.Models.ViewModels.DashboardViewModel

@{
    ViewData["Title"] = "داشبورد";

    var summary = Model.Summary;
    bool WidgetEnabled(string key) => Model.Widgets.ContainsKey(key);
    string WidgetTitle(string key, string fallback) => Model.Widgets.TryGetValue(key, out var w) ? w.Title : fallback;
    string WidgetIcon(string key, string fallback) => Model.Widgets.TryGetValue(key, out var w) ? w.Icon : fallback;
    int WidgetOrder(string key) => Model.Widgets.TryGetValue(key, out var w) ? w.SortOrder : 999;
    int WidgetSpan(string key) => Model.Widgets.TryGetValue(key, out var w) ? w.Size switch { "sm" => 3, "md" => 6, "lg" => 9, _ => 12 } : 12;

    // عرض ستون نمودار نسبت به بزرگ‌ترین مقدار ماهانه
    string Pct(decimal value)
    {
        if (summary == null || summary.MaxMonthlyValue <= 0 || value <= 0) return "0%";
        var percent = (double)(value / summary.MaxMonthlyValue) * 100;
        return Math.Max(percent, 1).ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }

    string DueBadge(MyFirstCoreApp.Application.Dashboard.DueChequeDto cheque)
    {
        if (cheque.DaysLeft < 0) return $"<span class=\"badge badge-danger\">{-cheque.DaysLeft} روز گذشته</span>";
        if (cheque.DaysLeft == 0) return "<span class=\"badge badge-warning\">امروز</span>";
        return $"<span class=\"badge badge-info\">{cheque.DaysLeft} روز مانده</span>";
    }

    string InvoiceDueBadge(MyFirstCoreApp.Application.Dashboard.DueInvoiceDto invoice)
    {
        if (invoice.DaysLeft < 0) return $"<span class=\"badge badge-danger\">{-invoice.DaysLeft} روز معوق</span>";
        if (invoice.DaysLeft == 0) return "<span class=\"badge badge-warning\">امروز</span>";
        return $"<span class=\"badge badge-info\">{invoice.DaysLeft} روز مانده</span>";
    }
}

<!-- هدر شرکت -->
<div class="row mb-3">
    <div class="col-12">
        <div class="card card-primary card-outline">
            <div class="card-body">
                <div class="d-flex justify-content-between align-items-center flex-wrap">
                    <div>
                        @if (Model.IsTenantOwner)
                        {
                            <a asp-action="Configure" class="btn btn-sm btn-outline-primary mb-2"><i class="fa fa-sliders"></i> تنظیم داشبورد</a>
                        }
                        <h4 class="mb-1">
                            <i class="fa fa-building"></i>
                            @Model.TenantName
                        </h4>

                        @if (!string.IsNullOrEmpty(Model.TenantLegalName))
                        {
                            <small class="text-muted">@Model.TenantLegalName</small>
                        }

                        @if (Model.ShowTenantSmsBalance)
                        {
                            <div class="mt-3">
                                <span class="text-muted">
                                    <i class="fa fa-sms"></i>
                                    اعتبار پیامک :
                                </span>

                                @if (Model.TenantSmsBalance?.Success == true)
                                {
                                    <strong class="text-success mr-1">
                                        @Model.TenantSmsBalance.BalanceAmount?.ToString("N0") تومان
                                    </strong>

                                    <span class="text-muted small">
                                        (تعداد پیامک قابل ارسال:
                                        @Model.TenantSmsBalance.BalanceCount?.ToString("N2"))
                                    </span>
                                }
                                else
                                {
                                    <span class="text-danger small mr-1">
                                        دریافت موجودی امکان‌پذیر نیست.
                                    </span>
                                }
                            </div>
                        }
                    </div>

                    <div class="text-left">
                        @if (Model.IsTenantOwner)
                        {
                            <span class="badge badge-success">
                                <i class="fa fa-crown"></i>
                                مالک شرکت
                            </span>
                        }

                        <div class="text-muted small mt-1">
                            امروز: <span dir="ltr">@Model.TodayText</span>

                            @if (!string.IsNullOrEmpty(Model.FiscalRangeText))
                            {
                                <span class="mx-1">|</span>
                                <span>
                                    سال مالی جاری:
                                    <span dir="ltr">@Model.FiscalRangeText</span>
                                </span>
                            }
                        </div>
                    </div>
                </div>
            </div>
        </div>
    </div>
</div>

@if (summary == null && (Model.ShowFinance || Model.ShowCheques || Model.ShowInvoices))
{
    <div class="alert alert-warning">
        <i class="fa fa-exclamation-triangle"></i>
        خلاصه‌ی مالی در حال حاضر در دسترس نیست. (اگر تازه به‌روزرسانی کرده‌اید، Migration مربوط به پروسیجرهای گزارش را اجرا کنید.)
    </div>
}

<style>
.dashboard-widgets{display:grid;grid-template-columns:repeat(12,minmax(0,1fr));gap:1rem}
.dashboard-widget{min-width:0;margin-bottom:0!important}
.dashboard-widget>.row{margin-left:-.5rem;margin-right:-.5rem}
@@media(max-width:767.98px){.dashboard-widgets{grid-template-columns:minmax(0,1fr)}.dashboard-widget{grid-column:span 1!important}}
</style>
<div class="dashboard-widgets">
@if (Model.ShowBankFinancingSummary && WidgetEnabled("bank-financing-summary"))
{
    <div class="card dashboard-widget card-outline card-info" style="order:@WidgetOrder("bank-financing-summary");grid-column:span @WidgetSpan("bank-financing-summary")" data-widget-size="@(Model.Widgets.TryGetValue("bank-financing-summary", out var bfWidget) ? bfWidget.Size : "md")">
        <div class="card-header d-flex justify-content-between align-items-center flex-wrap">
            <h3 class="card-title"><i class="@(WidgetIcon("bank-financing-summary", "fa-solid fa-landmark"))"></i> @(WidgetTitle("bank-financing-summary", "خلاصه تسهیلات بانکی"))</h3>
            <a asp-area="Banking" asp-controller="BankFinancingReports" asp-action="Index" class="btn btn-sm btn-outline-info">گزارش کامل تسهیلات</a>
        </div>
        <div class="card-body pb-2">
            <div class="row">
                <div class="col-6 col-lg-3">
                    <div class="info-box"><span class="info-box-icon bg-info"><i class="fa-solid fa-file-contract"></i></span>
                        <div class="info-box-content"><span class="info-box-text">قراردادهای فعال</span><span class="info-box-number">@Model.BankFinancingCount</span></div>
                    </div>
                </div>
                <div class="col-6 col-lg-3">
                    <div class="info-box"><span class="info-box-icon bg-primary"><i class="fa-solid fa-scale-balanced"></i></span>
                        <div class="info-box-content"><span class="info-box-text">مانده اصل بدهی (ریال)</span><span class="info-box-number persian-number-comma">@Model.BankFinancingOutstandingPrincipal.ToString("N0")</span></div>
                    </div>
                </div>
                <div class="col-6 col-lg-3">
                    <div class="info-box"><span class="info-box-icon bg-danger"><i class="fa-solid fa-calendar-xmark"></i></span>
                        <div class="info-box-content"><span class="info-box-text">اقساط معوق</span><span class="info-box-number">@Model.OverdueBankFinancingInstallmentCount</span><small class="persian-number-comma">@Model.OverdueBankFinancingAmount.ToString("N0") ریال</small></div>
                    </div>
                </div>
            </div>
        </div>
    </div>
}

@if (Model.ShowCheques && summary != null && WidgetEnabled("cheques-summary"))
{
    <div class="card dashboard-widget card-outline card-success" style="order:@WidgetOrder("cheques-summary");grid-column:span @WidgetSpan("cheques-summary")" data-widget-size="@(Model.Widgets.TryGetValue("cheques-summary", out var chWidget) ? chWidget.Size : "md")">
        <div class="card-header d-flex justify-content-between align-items-center flex-wrap">
            <h3 class="card-title"><i class="@(WidgetIcon("cheques-summary", "fa fa-money-check-dollar"))"></i> @(WidgetTitle("cheques-summary", "خلاصه چک"))</h3>
            <a asp-area="Banking" asp-controller="Cheques" asp-action="Index" class="btn btn-sm btn-outline-success">گزارش کامل چک‌ها</a>
        </div>
        <div class="card-body pb-2">
            <div class="row">
                <div class="col-6 col-lg-3">
                    <div class="info-box">
                        <span class="info-box-icon bg-success"><i class="fa fa-arrow-down"></i></span>
                        <div class="info-box-content">
                            <span class="info-box-text">چک‌های دریافتنی در جریان</span>
                            <span class="info-box-number">@summary.PendingReceivedChequeCount</span>
                            <small class="persian-number-comma">@summary.PendingReceivedChequeAmount.ToString("N0") ریال</small>
                        </div>
                    </div>
                </div>
                <div class="col-6 col-lg-3">
                    <div class="info-box">
                        <span class="info-box-icon bg-danger"><i class="fa fa-arrow-up"></i></span>
                        <div class="info-box-content">
                            <span class="info-box-text">چک‌های پرداختنی در جریان</span>
                            <span class="info-box-number">@summary.PendingIssuedChequeCount</span>
                            <small class="persian-number-comma">@summary.PendingIssuedChequeAmount.ToString("N0") ریال</small>
                        </div>
                    </div>
                </div>
                <div class="col-6 col-lg-3">
                    <div class="info-box">
                        <span class="info-box-icon bg-warning"><i class="fa fa-calendar-check"></i></span>
                        <div class="info-box-content">
                            <span class="info-box-text">چک دریافتنی برای پیگیری</span>
                            <span class="info-box-number">@summary.DueReceivedCheques.Count</span>
                            <small class="text-muted">سررسید گذشته یا تا @((summary.DueUntil.DayNumber - summary.Today.DayNumber)) روز آینده</small>
                        </div>
                    </div>
                </div>
                <div class="col-6 col-lg-3">
                    <div class="info-box">
                        <span class="info-box-icon bg-secondary"><i class="fa fa-calendar-day"></i></span>
                        <div class="info-box-content">
                            <span class="info-box-text">چک پرداختنی برای پیگیری</span>
                            <span class="info-box-number">@summary.DueIssuedCheques.Count</span>
                            <small class="text-muted">سررسید گذشته یا تا @((summary.DueUntil.DayNumber - summary.Today.DayNumber)) روز آینده</small>
                        </div>
                    </div>
                </div>
            </div>
            <div class="small text-muted mb-1">
                چک‌های در جریان شامل چک‌های تعیین‌تکلیف‌نشده است. موارد قابل پیگیری بر اساس سررسید گذشته یا نزدیک نمایش داده می‌شوند.
            </div>
        </div>
    </div>
}

@if (Model.ShowProjectSummary && WidgetEnabled("projects-summary"))
{
    <div class="card dashboard-widget card-outline card-primary" style="order:@WidgetOrder("projects-summary");grid-column:span @WidgetSpan("projects-summary")">
        <div class="card-header d-flex justify-content-between align-items-center flex-wrap">
            <h3 class="card-title"><i class="@(WidgetIcon("projects-summary", "fa fa-diagram-project"))"></i> @(WidgetTitle("projects-summary", "خلاصه پروژه‌ها"))</h3>
            <a asp-area="Projects" asp-controller="ProjectReports" asp-action="Index" class="btn btn-sm btn-outline-primary">گزارش کامل پروژه‌ها</a>
        </div>
        <div class="card-body pb-2">
            <div class="row">
                <div class="col-6 col-lg-3"><div class="info-box"><span class="info-box-icon bg-primary"><i class="fa fa-play"></i></span><div class="info-box-content"><span class="info-box-text">در حال اجرا</span><span class="info-box-number">@Model.ActiveProjectCount</span></div></div></div>
                <div class="col-6 col-lg-3"><div class="info-box"><span class="info-box-icon bg-warning"><i class="fa fa-pause"></i></span><div class="info-box-content"><span class="info-box-text">متوقف</span><span class="info-box-number">@Model.OnHoldProjectCount</span></div></div></div>
                <div class="col-6 col-lg-3"><div class="info-box"><span class="info-box-icon bg-success"><i class="fa fa-check"></i></span><div class="info-box-content"><span class="info-box-text">تکمیل‌شده</span><span class="info-box-number">@Model.CompletedProjectCount</span></div></div></div>
                <div class="col-6 col-lg-3"><div class="info-box"><span class="info-box-icon bg-danger"><i class="fa fa-clock"></i></span><div class="info-box-content"><span class="info-box-text">مرحله عقب‌افتاده</span><span class="info-box-number">@Model.DelayedProjectStageCount</span></div></div></div>
            </div>
            @if (Model.DelayedProjectStages.Count > 0)
            {
                <h6 class="mt-1">پیگیری مرحله‌های عقب‌افتاده</h6>
                <div class="list-group list-group-flush">
                    @foreach (var stage in Model.DelayedProjectStages)
                    {
                        <div class="list-group-item d-flex justify-content-between align-items-center flex-wrap">
                            <span><strong>@stage.ProjectTitle</strong> — @stage.StageTitle</span>
                            <span class="badge badge-danger">@stage.DelayDays روز تأخیر</span>
                        </div>
                    }
                </div>
            }
            else
            {
                <div class="text-muted small">مرحله عقب‌افتاده‌ای برای پیگیری وجود ندارد.</div>
            }
        </div>
    </div>
}

@if (summary != null && Model.ShowFinance && WidgetEnabled("finance-summary"))
{
    <!-- خلاصه‌ی مالی -->
    <div class="dashboard-widget" style="order:@WidgetOrder("finance-summary");grid-column:span @WidgetSpan("finance-summary")">
        <h5><i class="@(WidgetIcon("finance-summary", "fa fa-wallet"))"></i> @WidgetTitle("finance-summary", "خلاصه مالی")</h5>
        <div class="row">
        <div class="col-lg-3 col-md-12 col-sm-6">
            <div class="small-box bg-info">
                <div class="inner">
                    <h3>@summary.CashAndBankBalance.ToString("N0")</h3>
                    <p>موجودی نقد و بانک (ریال)</p>
                </div>
                <div class="icon"><i class="fa fa-wallet"></i></div>
            </div>
        </div>
        <div class="col-lg-3 col-md-12 col-sm-6">
            <div class="small-box bg-success">
                <div class="inner">
                    <h3>@summary.ReceivableBalance.ToString("N0")</h3>
                    <p>مطالبات (دریافتنی‌ها)</p>
                </div>
                <div class="icon"><i class="fa fa-hand-holding-dollar"></i></div>
            </div>
        </div>
        <div class="col-lg-3 col-md-12 col-sm-6">
            <div class="small-box bg-danger">
                <div class="inner">
                    <h3>@summary.PayableBalance.ToString("N0")</h3>
                    <p>بدهی‌ها (پرداختنی‌ها)</p>
                </div>
                <div class="icon"><i class="fa fa-file-invoice-dollar"></i></div>
            </div>
        </div>
        <div class="col-lg-3 col-md-12 col-sm-6">
            <div class="small-box bg-primary">
                <div class="inner">
                    <h3>@((summary.SalesTotal - summary.PurchasesTotal).ToString("N0"))</h3>
                    <p>فروش منهای خرید (سال مالی)</p>
                </div>
                <div class="icon"><i class="fa fa-chart-line"></i></div>
                <a asp-area="Accounting" asp-controller="Reports" asp-action="Invoices" class="small-box-footer">
                    گزارش فاکتورها <i class="fa fa-arrow-circle-left"></i>
                </a>
            </div>
        </div>
    </div>
}

@if (summary != null && Model.ShowInvoices && WidgetEnabled("invoices-summary"))
{
    <!-- فاکتورهای باز -->
    <div class="dashboard-widget" style="order:@WidgetOrder("invoices-summary");grid-column:span @WidgetSpan("invoices-summary")">
        <h5><i class="@(WidgetIcon("invoices-summary", "fa fa-file-invoice"))"></i> @WidgetTitle("invoices-summary", "خلاصه فاکتورها")</h5>
        <div class="row">
        <div class="col-lg-3 col-md-6 col-sm-12">
            <div class="info-box">
                <span class="info-box-icon bg-success"><i class="fa fa-cart-shopping"></i></span>
                <div class="info-box-content">
                    <span class="info-box-text">فروش سال مالی</span>
                    <span class="info-box-number">@summary.SalesTotal.ToString("N0")</span>
                </div>
            </div>
        </div>
        <div class="col-lg-3 col-md-6 col-sm-12">
            <div class="info-box">
                <span class="info-box-icon bg-warning"><i class="fa fa-truck"></i></span>
                <div class="info-box-content">
                    <span class="info-box-text">خرید سال مالی</span>
                    <span class="info-box-number">@summary.PurchasesTotal.ToString("N0")</span>
                </div>
            </div>
        </div>
        <div class="col-lg-3 col-md-6 col-sm-12">
            <div class="info-box">
                <span class="info-box-icon bg-info"><i class="fa fa-hourglass-half"></i></span>
                <div class="info-box-content">
                    <span class="info-box-text">فاکتور فروش باز (@summary.OpenSaleCount)</span>
                    <span class="info-box-number">@summary.OpenSaleRemaining.ToString("N0")</span>
                    @if (summary.OverdueSaleCount > 0)
                    {
                        <span class="progress-description text-danger">معوق: @summary.OverdueSaleCount | @summary.OverdueSaleRemaining.ToString("N0")</span>
                    }
                </div>
            </div>
        </div>
        <div class="col-lg-3 col-md-6 col-sm-12">
            <div class="info-box">
                <span class="info-box-icon bg-danger"><i class="fa fa-hourglass-half"></i></span>
                <div class="info-box-content">
                    <span class="info-box-text">فاکتور خرید باز (@summary.OpenPurchaseCount)</span>
                    <span class="info-box-number">@summary.OpenPurchaseRemaining.ToString("N0")</span>
                    @if (summary.OverduePurchaseCount > 0)
                    {
                        <span class="progress-description text-danger">معوق: @summary.OverduePurchaseCount | @summary.OverduePurchaseRemaining.ToString("N0")</span>
                    }
                </div>
            </div>
        </div>
        </div>
    </div>
}

@if (summary != null && Model.ShowCheques && WidgetEnabled("cheques-due"))
{
    <!-- چک‌ها -->
    <div class="dashboard-widget" style="order:@WidgetOrder("cheques-due");grid-column:span @WidgetSpan("cheques-due")">
        <h5><i class="@(WidgetIcon("cheques-due", "fa fa-calendar-check"))"></i> @WidgetTitle("cheques-due", "چک‌های سررسید")</h5>
        <div class="row">
        <div class="col-lg-6">
            <div class="card card-success card-outline">
                <div class="card-header">
                    <h3 class="card-title">
                        <i class="fa fa-money-check-dollar"></i>
                        چک‌های دریافتنیِ سررسید
                    </h3>
                    <div class="card-tools">
                        <span class="badge badge-success" title="در انتظار وصول">
                            @summary.PendingReceivedChequeCount چک | @summary.PendingReceivedChequeAmount.ToString("N0")
                        </span>
                    </div>
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var cheque in summary.DueReceivedCheques)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Banking" asp-controller="Cheques" asp-action="Details" asp-route-id="@cheque.Id">@cheque.ChequeNumber</a>
                                    </td>
                                    <td>@cheque.ContactName</td>
                                    <td class="text-left">@cheque.Amount.ToString("N0")</td>
                                    <td dir="ltr" class="text-right">@MyFirstCoreApp.Application.Common.Utilities.PersianDate.Format(cheque.DueDate)</td>
                                    <td>@Html.Raw(DueBadge(cheque))</td>
                                </tr>
                            }
                            @if (!summary.DueReceivedCheques.Any())
                            {
                                <tr><td class="text-center text-muted p-3">چک دریافتنیِ سررسیدشده یا نزدیک نداریم.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
                <div class="card-footer text-center">
                    <a asp-area="Banking" asp-controller="Cheques" asp-action="Index" asp-route-direction="1">همه‌ی چک‌های دریافتنی</a>
                </div>
            </div>
        </div>

        <div class="col-lg-6">
            <div class="card card-danger card-outline">
                <div class="card-header">
                    <h3 class="card-title">
                        <i class="fa fa-money-check"></i>
                        چک‌های پرداختنیِ سررسید
                    </h3>
                    <div class="card-tools">
                        <span class="badge badge-danger" title="در انتظار پاس">
                            @summary.PendingIssuedChequeCount چک | @summary.PendingIssuedChequeAmount.ToString("N0")
                        </span>
                    </div>
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var cheque in summary.DueIssuedCheques)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Banking" asp-controller="Cheques" asp-action="Details" asp-route-id="@cheque.Id">@cheque.ChequeNumber</a>
                                    </td>
                                    <td>@cheque.ContactName</td>
                                    <td class="text-left">@cheque.Amount.ToString("N0")</td>
                                    <td dir="ltr" class="text-right">@MyFirstCoreApp.Application.Common.Utilities.PersianDate.Format(cheque.DueDate)</td>
                                    <td>@Html.Raw(DueBadge(cheque))</td>
                                </tr>
                            }
                            @if (!summary.DueIssuedCheques.Any())
                            {
                                <tr><td class="text-center text-muted p-3">چک پرداختنیِ سررسیدشده یا نزدیک نداریم.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
                <div class="card-footer text-center">
                    <a asp-area="Banking" asp-controller="Cheques" asp-action="Index" asp-route-direction="2">همه‌ی چک‌های پرداختنی</a>
                </div>
            </div>
        </div>
    </div>
}

@if (summary != null && Model.ShowInvoices && WidgetEnabled("invoices-summary"))
{
    <!-- فاکتورهای معوق / نزدیک به سررسید -->
    <div class="dashboard-widget" style="order:@WidgetOrder("invoices-summary");grid-column:span @WidgetSpan("invoices-summary")">
        <div class="row">
        <div class="col-lg-6">
            <div class="card card-success card-outline">
                <div class="card-header">
                    <h3 class="card-title">
                        <i class="fa fa-calendar-check"></i>
                        فاکتورهای فروشِ سررسید (دریافتنی)
                    </h3>
                    @if (summary.OverdueSaleCount > 0)
                    {
                        <div class="card-tools">
                            <span class="badge badge-danger">@summary.OverdueSaleCount معوق | @summary.OverdueSaleRemaining.ToString("N0")</span>
                        </div>
                    }
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var invoice in summary.DueSaleInvoices)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Invoicing" asp-controller="Invoices" asp-action="Details" asp-route-id="@invoice.Id">@invoice.Number</a>
                                    </td>
                                    <td>@invoice.ContactName</td>
                                    <td class="text-left">@invoice.Remaining.ToString("N0")</td>
                                    <td dir="ltr" class="text-right">@MyFirstCoreApp.Application.Common.Utilities.PersianDate.Format(invoice.DueDate)</td>
                                    <td>@Html.Raw(InvoiceDueBadge(invoice))</td>
                                </tr>
                            }
                            @if (!summary.DueSaleInvoices.Any())
                            {
                                <tr><td class="text-center text-muted p-3">فاکتور فروشِ معوق یا نزدیک سررسید نداریم.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
                <div class="card-footer text-center">
                    <a asp-area="Accounting" asp-controller="Reports" asp-action="Invoices" asp-route-invoiceType="2" asp-route-onlyOverdue="true">همه‌ی فاکتورهای فروش معوق</a>
                </div>
            </div>
        </div>

        <div class="col-lg-6">
            <div class="card card-danger card-outline">
                <div class="card-header">
                    <h3 class="card-title">
                        <i class="fa fa-calendar-xmark"></i>
                        فاکتورهای خریدِ سررسید (پرداختنی)
                    </h3>
                    @if (summary.OverduePurchaseCount > 0)
                    {
                        <div class="card-tools">
                            <span class="badge badge-danger">@summary.OverduePurchaseCount معوق | @summary.OverduePurchaseRemaining.ToString("N0")</span>
                        </div>
                    }
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var invoice in summary.DuePurchaseInvoices)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Invoicing" asp-controller="Invoices" asp-action="Details" asp-route-id="@invoice.Id">@invoice.Number</a>
                                    </td>
                                    <td>@invoice.ContactName</td>
                                    <td class="text-left">@invoice.Remaining.ToString("N0")</td>
                                    <td dir="ltr" class="text-right">@MyFirstCoreApp.Application.Common.Utilities.PersianDate.Format(invoice.DueDate)</td>
                                    <td>@Html.Raw(InvoiceDueBadge(invoice))</td>
                                </tr>
                            }
                            @if (!summary.DuePurchaseInvoices.Any())
                            {
                                <tr><td class="text-center text-muted p-3">فاکتور خریدِ معوق یا نزدیک سررسید نداریم.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
                <div class="card-footer text-center">
                    <a asp-area="Accounting" asp-controller="Reports" asp-action="Invoices" asp-route-invoiceType="3" asp-route-onlyOverdue="true">همه‌ی فاکتورهای خرید معوق</a>
                </div>
            </div>
        </div>
        </div>
    </div>
}

@if (summary != null && Model.ShowFinance)
{
    <!-- مانده‌ی طرف حساب‌ها -->
    @if (WidgetEnabled("balances-summary"))
    {
    <div class="dashboard-widget" style="order:@WidgetOrder("balances-summary");grid-column:span @WidgetSpan("balances-summary")">
        <h5><i class="@(WidgetIcon("balances-summary", "fa fa-scale-balanced"))"></i> @WidgetTitle("balances-summary", "بدهکاران و بستانکاران")</h5>
        <div class="row">
        <div class="col-lg-6">
            <div class="card card-outline card-success">
                <div class="card-header">
                    <a asp-area="Accounting" asp-controller="Reports" asp-action="Debtors">
                        <h3 class="card-title"><i class="fa fa-arrow-down"></i> بدهکاران برتر (به ما بدهکارند)</h3>
                    </a>
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var contact in summary.TopDebtors)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Accounting" asp-controller="Reports" asp-action="Contact" asp-route-contactId="@contact.ContactId">@contact.Name</a>
                                    </td>
                                    <td class="text-left font-weight-bold">@contact.Balance.ToString("N0")</td>
                                </tr>
                            }
                            @if (!summary.TopDebtors.Any())
                            {
                                <tr><td class="text-center text-muted p-3">طرف حساب بدهکاری وجود ندارد.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
            </div>
        </div>

        <div class="col-lg-6">
            <div class="card card-outline card-danger">
                <div class="card-header">
                    <a asp-area="Accounting" asp-controller="Reports" asp-action="Creditors">
                        <h3 class="card-title"><i class="fa fa-arrow-up"></i> بستانکاران برتر (ما به آن‌ها بدهکاریم)</h3>
                    </a>
                </div>
                <div class="card-body p-0">
                    <table class="table table-sm mb-0">
                        <tbody>
                            @foreach (var contact in summary.TopCreditors)
                            {
                                <tr>
                                    <td>
                                        <a asp-area="Accounting" asp-controller="Reports" asp-action="Contact" asp-route-contactId="@contact.ContactId">@contact.Name</a>
                                    </td>
                                    <td class="text-left font-weight-bold">@Math.Abs(contact.Balance).ToString("N0")</td>
                                </tr>
                            }
                            @if (!summary.TopCreditors.Any())
                            {
                                <tr><td class="text-center text-muted p-3">طرف حساب بستانکاری وجود ندارد.</td></tr>
                            }
                        </tbody>
                    </table>
                </div>
            </div>
        </div>
    </div>
    
    }

    @if (WidgetEnabled("monthly-flow"))
{
<!-- جریان ماهانه (بدون وابستگی به کتابخانه‌ی نمودار) -->
    <div class="row dashboard-widget" style="order:@WidgetOrder("monthly-flow");grid-column:span @WidgetSpan("monthly-flow")">
        <div class="col-12">
            <div class="card">
                <div class="card-header">
                    <h3 class="card-title"><i class="@(WidgetIcon("monthly-flow", "fa fa-chart-simple"))"></i> @WidgetTitle("monthly-flow", "جریان ماهانه‌ی سال مالی")</h3>
                    <div class="card-tools small">
                        <span class="badge badge-success">فروش</span>
                        <span class="badge badge-warning">خرید</span>
                        <span class="badge badge-info">دریافت</span>
                        <span class="badge badge-danger">پرداخت</span>
                    </div>
                </div>
                <div class="card-body p-0 table-responsive">
                    <table class="table table-sm mb-0">
                        <thead>
                            <tr>
                                <th style="width:110px">ماه</th>
                                <th>فروش / خرید</th>
                                <th>دریافت / پرداخت</th>
                            </tr>
                        </thead>
                        <tbody>
                            @foreach (var month in summary.Months)
                            {
                                <tr>
                                    <td>@month.MonthName <small class="text-muted" dir="ltr">@month.Label</small></td>
                                    <td>
                                        <div class="progress mb-1" style="height:12px" title="فروش: @month.Sales.ToString("N0")">
                                            <div class="progress-bar bg-success" style="width:@Pct(month.Sales)"></div>
                                        </div>
                                        <div class="progress" style="height:12px" title="خرید: @month.Purchases.ToString("N0")">
                                            <div class="progress-bar bg-warning" style="width:@Pct(month.Purchases)"></div>
                                        </div>
                                    </td>
                                    <td>
                                        <div class="progress mb-1" style="height:12px" title="دریافت: @month.Received.ToString("N0")">
                                            <div class="progress-bar bg-info" style="width:@Pct(month.Received)"></div>
                                        </div>
                                        <div class="progress" style="height:12px" title="پرداخت: @month.Paid.ToString("N0")">
                                            <div class="progress-bar bg-danger" style="width:@Pct(month.Paid)"></div>
                                        </div>
                                    </td>
                                </tr>
                            }
                        </tbody>
                    </table>
                </div>
                <div class="card-footer text-muted small">
                    فروش و خرید: فاکتورهای قطعی. دریافت و پرداخت: پرداخت‌های قطعی. (با نگه داشتن ماوس مبلغ دقیق دیده می‌شود.)
                </div>
            </div>
        </div>
    </div>
}

@if (Model.MonthlyObligations.Any() && (Model.ShowBankFinancingSummary || Model.ShowCheques) && WidgetEnabled("monthly-obligations"))
{
    <style>
        .monthly-obligations-container { max-width: 100%; min-width: 0; overflow-x: hidden; }
        #mobileMonthlyObligations .card, #monthlyObligationModal .card { max-width: 100%; min-width: 0; }
        #mobileMonthlyObligations strong, #monthlyObligationModal strong { overflow-wrap: anywhere; word-break: break-word; }
        @@media (max-width: 767.98px) {
            #monthlyObligationModal .modal-dialog { max-width: calc(100vw - 1rem); margin: .5rem; }
            #monthlyObligationModal .modal-content, #monthlyObligationModal .modal-body { overflow-x: hidden; }
        }
    </style>
    <div class="row dashboard-widget" style="order:@WidgetOrder("monthly-obligations");grid-column:span @WidgetSpan("monthly-obligations")">
        <div class="col-12">
            <div class="card card-outline card-info">
                <div class="card-header">
                    <h3 class="card-title"><i class="@(WidgetIcon("monthly-obligations", "fa fa-calendar-alt"))"></i> @WidgetTitle("monthly-obligations", "تعهدات ماهانه")</h3>
                </div>
                <div class="card-body monthly-obligations-container">
                    <!-- دسکتاپ: AG Grid -->
                    <div id="monthlyObligationsGrid" class="ag-theme-alpine d-none d-md-block" style="height: 430px; width: 100%;"></div>
                    <!-- موبایل: کارت‌های واکنش‌گرا، بدون اسکرول افقی -->
                    <div id="mobileMonthlyObligations" class="d-md-none"></div>
                </div>
                <div class="card-footer text-muted small">
                    مبالغ بر اساس مانده اقساط و چک‌های پرداختنیِ تسویه‌نشده محاسبه شده‌اند؛ اقساط و چک‌های سررسیدگذشته ماه جاری نیز لحاظ می‌شوند.
                    برای مشاهده ریز اقلام هر ماه روی «جزئیات» بزنید.
                </div>
            </div>
        </div>
    </div>

    <div class="modal fade" id="monthlyObligationModal" tabindex="-1" role="dialog" aria-hidden="true">
        <div class="modal-dialog modal-lg modal-dialog-scrollable" role="document">
            <div class="modal-content">
                <div class="modal-header">
                    <h5 class="modal-title" id="monthlyObligationTitle">جزئیات تعهدات ماهانه</h5>
                    <button type="button" class="close" data-dismiss="modal" aria-label="بستن"><span aria-hidden="true">&times;</span></button>
                </div>
                <div class="modal-body monthly-obligations-container" id="monthlyObligationBody">
                    <section>
                        <h6 class="font-weight-bold">اقساط تسهیلات</h6>
                        <div id="monthlyInstallmentsGrid" class="ag-theme-alpine d-none d-md-block" style="height: 260px; width: 100%;"></div>
                        <div id="mobileMonthlyInstallments" class="d-md-none"></div>
                    </section>
                    <section class="mt-3">
                        <h6 class="font-weight-bold">چک‌های پرداختنی</h6>
                        <div id="monthlyChequesGrid" class="ag-theme-alpine d-none d-md-block" style="height: 260px; width: 100%;"></div>
                        <div id="mobileMonthlyCheques" class="d-md-none"></div>
                    </section>
                </div>
            </div>
        </div>
    </div>

    @section Scripts {
        <script>
            (function () {
                const url = '@Url.Action("MonthlyObligations", "Dashboard")';
                const monthlyRows = @Html.Raw(System.Text.Json.JsonSerializer.Serialize(Model.MonthlyObligations.Select(x => new { monthKey = x.MonthKey, monthLabel = x.MonthLabel, installmentPaidAmount = x.InstallmentPaidAmount, installmentAmount = x.InstallmentAmount, installmentCount = x.InstallmentCount, chequeAmount = x.ChequeAmount, chequeCount = x.ChequeCount })));
                const showInstallments = @Model.ShowBankFinancingSummary.ToString().ToLowerInvariant();
                const showCheques = @Model.ShowCheques.ToString().ToLowerInvariant();
                let monthlyGridApi = null;
                let installmentGridApi = null;
                let chequeGridApi = null;

                function money(value) {
                    return Number(value || 0).toLocaleString('fa-IR');
                }
                function isMobile() {
                    return window.matchMedia('(max-width: 767.98px)').matches;
                }
                function safeText(value) {
                    return value == null ? '' : String(value);
                }
                function addMobileCard(container, title, rows) {
                    const card = document.createElement('div');
                    card.className = 'card card-outline card-light mb-2';
                    const header = document.createElement('div');
                    header.className = 'card-header py-2';
                    const strong = document.createElement('strong');
                    strong.textContent = title;
                    header.appendChild(strong);
                    card.appendChild(header);
                    const body = document.createElement('div');
                    body.className = 'card-body py-2';
                    rows.forEach(item => {
                        const row = document.createElement('div');
                        row.className = 'd-flex justify-content-between align-items-start py-1';
                        const label = document.createElement('span');
                        label.className = 'text-muted small ml-2';
                        label.textContent = item[0];
                        const value = document.createElement('strong');
                        value.className = 'text-left';
                        value.textContent = safeText(item[1]) || '—';
                        row.append(label, value);
                        body.appendChild(row);
                    });
                    card.appendChild(body);
                    container.appendChild(card);
                    return card;
                }
                function renderMonthlyMobile() {
                    const container = document.getElementById('mobileMonthlyObligations');
                    container.replaceChildren();
                    monthlyRows.forEach(month => {
                        const total = (month.installmentAmount || 0) + (month.chequeAmount || 0);
                        const card = document.createElement('div');
                        card.className = 'card card-outline card-info mb-2';
                        const header = document.createElement('div');
                        header.className = 'card-header py-2 d-flex justify-content-between align-items-center';
                        const name = document.createElement('strong');
                        name.textContent = month.monthLabel;
                        const sum = document.createElement('strong');
                        sum.className = 'text-primary';
                        sum.textContent = money(total);
                        header.append(name, sum);
                        card.appendChild(header);
                        const body = document.createElement('div');
                        body.className = 'card-body py-2';
                        if (showInstallments) {
                            const row = document.createElement('div');
                            row.className = 'd-flex justify-content-between py-1';
                            row.innerHTML = '<span class="text-muted small">مانده اقساط (' + money(month.installmentCount) + ')</span>';
                            const value = document.createElement('strong');
                            value.textContent = money(month.installmentAmount);
                            row.appendChild(value);
                            body.appendChild(row);
                            const paidRow = document.createElement('div');
                            paidRow.className = 'd-flex justify-content-between py-1';
                            paidRow.innerHTML = '<span class="text-muted small">پرداخت‌شده اقساط</span>';
                            const paidValue = document.createElement('strong');
                            paidValue.textContent = money(month.installmentPaidAmount);
                            paidRow.appendChild(paidValue);
                            body.appendChild(paidRow);
                        }
                        if (showCheques) {
                            const row = document.createElement('div');
                            row.className = 'd-flex justify-content-between py-1';
                            row.innerHTML = '<span class="text-muted small">چک‌ها (' + money(month.chequeCount) + ')</span>';
                            const value = document.createElement('strong');
                            value.textContent = money(month.chequeAmount);
                            row.appendChild(value);
                            body.appendChild(row);
                        }
                        const button = document.createElement('button');
                        button.type = 'button';
                        button.className = 'btn btn-sm btn-outline-primary btn-block mt-2 js-open-month';
                        button.dataset.month = month.monthKey;
                        button.dataset.label = month.monthLabel;
                        button.textContent = 'مشاهده جزئیات';
                        body.appendChild(button);
                        card.appendChild(body);
                        container.appendChild(card);
                    });
                }
                function createGrid(elementId, columnDefs, height) {
                    const element = document.getElementById(elementId);
                    if (!element || typeof AgGridHelper === 'undefined') return null;
                    const options = {
                        columnDefs: columnDefs,
                        enableRtl: true,
                        defaultColDef: {
                            sortable: true,
                            resizable: true,
                            minWidth: 75,
                            flex: 1,
                            cellStyle: { textAlign: 'right', direction: 'rtl' },
                            headerClass: 'ag-right-aligned-header'
                        },
                        suppressHorizontalScroll: true,
                        domLayout: 'normal',
                        rowHeight: 42,
                        headerHeight: 42,
                        overlayNoRowsTemplate: '<span>داده‌ای برای نمایش نیست</span>'
                    };
                    return AgGridHelper.createPersistent(element, options);
                }
                function openMonth(monthKey, monthLabel) {
                    document.getElementById('monthlyObligationTitle').textContent = 'تعهدات ' + monthLabel;
                    document.getElementById('mobileMonthlyInstallments').replaceChildren();
                    document.getElementById('mobileMonthlyCheques').replaceChildren();
                    $('#monthlyObligationModal').modal('show');

                    fetch(url + '?monthKey=' + encodeURIComponent(monthKey), {
                        headers: { 'X-Requested-With': 'XMLHttpRequest' }
                    }).then(response => {
                        if (!response.ok) throw new Error('دریافت جزئیات با خطا مواجه شد.');
                        return response.json();
                    }).then(data => {
                        const installments = data.installments || [];
                        const cheques = data.cheques || [];
                        if (isMobile()) {
                            installments.forEach(item => addMobileCard(
                                document.getElementById('mobileMonthlyInstallments'),
                                item.title + ' - قسط ' + item.number,
                                [['سررسید', item.dueDate], ['مبلغ قسط', money(item.totalAmount)], ['پرداخت‌شده', money(item.paidAmount)], ['مانده قسط', money(item.remainingAmount)]]
                            ));
                            cheques.forEach(item => addMobileCard(
                                document.getElementById('mobileMonthlyCheques'),
                                'چک ' + item.number,
                                [['طرف حساب', item.contact], ['سررسید', item.dueDate], ['مبلغ', money(item.amount)], ['وضعیت', item.status]]
                            ));
                        } else {
                            if (installmentGridApi) installmentGridApi.setGridOption('rowData', installments);
                            if (chequeGridApi) chequeGridApi.setGridOption('rowData', cheques);
                            setTimeout(function () {
                                if (installmentGridApi) installmentGridApi.sizeColumnsToFit();
                                if (chequeGridApi) chequeGridApi.sizeColumnsToFit();
                            }, 100);
                        }
                        if (!installments.length) {
                            document.getElementById('mobileMonthlyInstallments').textContent = 'قسطی برای این ماه ثبت نشده است.';
                        }
                        if (!cheques.length) {
                            document.getElementById('mobileMonthlyCheques').textContent = 'چک پرداختنی برای این ماه ثبت نشده است.';
                        }
                    }).catch(error => {
                        document.getElementById('monthlyObligationBody').textContent =
                            error.message || 'خطا در دریافت اطلاعات ماه.';
                    });
                }

                document.addEventListener('click', function (event) {
                    const button = event.target.closest('.js-open-month');
                    if (!button) return;
                    openMonth(button.dataset.month, button.dataset.label);
                });

                if (typeof AgGridHelper !== 'undefined') {
                    const monthColumns = [
                        { field: 'monthLabel', headerName: 'ماه سررسید', minWidth: 110 },
                        ...(showInstallments ? [
                            { field: 'installmentCount', headerName: 'تعداد قسط', maxWidth: 100, valueFormatter: p => money(p.value) },
                            { field: 'installmentPaidAmount', headerName: 'پرداخت‌شده اقساط', minWidth: 140, valueFormatter: p => money(p.value) },
                            { field: 'installmentAmount', headerName: 'مانده اقساط', minWidth: 130, valueFormatter: p => money(p.value) }
                        ] : []),
                        ...(showCheques ? [
                            { field: 'chequeCount', headerName: 'تعداد چک', maxWidth: 100, valueFormatter: p => money(p.value) },
                            { field: 'chequeAmount', headerName: 'مبلغ چک‌ها', minWidth: 130, valueFormatter: p => money(p.value) }
                        ] : []),
                        {
                            headerName: 'جمع تعهدات',
                            minWidth: 140,
                            valueGetter: p => (p.data.installmentAmount || 0) + (p.data.chequeAmount || 0),
                            valueFormatter: p => money(p.value)
                        },
                        {
                            headerName: 'جزئیات',
                            minWidth: 95,
                            maxWidth: 110,
                            sortable: false,
                            cellRenderer: p => '<button type="button" class="btn btn-xs btn-outline-primary js-open-month" data-month="' +
                                safeText(p.data.monthKey) + '" data-label="' + safeText(p.data.monthLabel).replace(/"/g, '&quot;') +
                                '">مشاهده</button>'
                        }
                    ];
                    monthlyGridApi = createGrid('monthlyObligationsGrid', monthColumns);
                    if (monthlyGridApi) monthlyGridApi.setGridOption('rowData', monthlyRows);

                    installmentGridApi = createGrid('monthlyInstallmentsGrid', [
                        { field: 'title', headerName: 'تسهیلات', minWidth: 150 },
                        { field: 'number', headerName: 'قسط', maxWidth: 80, valueFormatter: p => 'قسط ' + money(p.value) },
                        { field: 'dueDate', headerName: 'سررسید', minWidth: 105 },
                        { field: 'totalAmount', headerName: 'مبلغ قسط', minWidth: 120, valueFormatter: p => money(p.value) },
                        { field: 'paidAmount', headerName: 'پرداخت‌شده', minWidth: 120, valueFormatter: p => money(p.value) },
                        { field: 'remainingAmount', headerName: 'مانده قسط', minWidth: 120, valueFormatter: p => money(p.value) }
                    ]);
                    chequeGridApi = createGrid('monthlyChequesGrid', [
                        { field: 'number', headerName: 'شماره چک', minWidth: 100 },
                        { field: 'contact', headerName: 'طرف حساب', minWidth: 130 },
                        { field: 'dueDate', headerName: 'سررسید', minWidth: 105 },
                        { field: 'amount', headerName: 'مبلغ', minWidth: 110, valueFormatter: p => money(p.value) },
                        { field: 'status', headerName: 'وضعیت', minWidth: 95 }
                    ]);
                }
                if (isMobile()) renderMonthlyMobile();
                window.addEventListener('resize', function () {
                    if (isMobile()) renderMonthlyMobile();
                    else if (monthlyGridApi) monthlyGridApi.sizeColumnsToFit();
                });
            })();
        </script>
    }
}

@if (WidgetEnabled("accounting-counters"))
{
<!-- شمارنده‌های حسابداری -->
<div class="dashboard-widget" style="order:@WidgetOrder("accounting-counters");grid-column:span @WidgetSpan("accounting-counters")">
    <h5><i class="@(WidgetIcon("accounting-counters", "fa fa-chart-column"))"></i> @WidgetTitle("accounting-counters", "شمارنده‌های حسابداری")</h5>
    <div class="row">
    <div class="col-lg-3 col-6">
        <div class="small-box bg-primary">
            <div class="inner">
                <h3>@Model.ContactCount</h3>
                <p>طرف حساب‌ها</p>
            </div>
            <div class="icon"><i class="fa fa-address-book"></i></div>
            <a asp-area="Accounting" asp-controller="Contacts" asp-action="Index" class="small-box-footer">
                مشاهده طرف حساب‌ها <i class="fa fa-arrow-circle-left"></i>
            </a>
        </div>
    </div>

    <div class="col-lg-3 col-6">
        <div class="small-box bg-secondary">
            <div class="inner">
                <h3>@Model.ProductCount</h3>
                <p>کالاها</p>
            </div>
            <div class="icon"><i class="fa fa-cube"></i></div>
            <a asp-area="Inventory" asp-controller="Products" asp-action="Index" class="small-box-footer">
                مشاهده کالاها <i class="fa fa-arrow-circle-left"></i>
            </a>
        </div>
    </div>

    <div class="col-lg-3 col-6">
        <div class="small-box bg-orange">
            <div class="inner">
                <h3>@Model.InvoiceCount</h3>
                <p>فاکتورها</p>
            </div>
            <div class="icon"><i class="fa fa-file-text"></i></div>
            <a asp-area="Invoicing" asp-controller="Invoices" asp-action="Index" class="small-box-footer">
                مشاهده فاکتورها <i class="fa fa-arrow-circle-left"></i>
            </a>
        </div>
    </div>

    <div class="col-lg-3 col-6">
        <div class="small-box bg-teal">
            <div class="inner">
                <h3>@Model.ChequeCount</h3>
                <p>چک‌های در انتظار وصول</p>
            </div>
            <div class="icon"><i class="fa fa-money"></i></div>
            <a asp-area="Banking" asp-controller="Cheques" asp-action="Index" class="small-box-footer">
                مشاهده چک‌ها <i class="fa fa-arrow-circle-left"></i>
            </a>
        </div>
    </div>
</div>

}

@if (Model.ShowSystemStats && WidgetEnabled("system-stats"))
{
    <!-- آمار کاربران و دسترسی‌ها (فقط برای دارندگان دسترسی «مشاهده کاربران») -->
    <div class="dashboard-widget" style="order:@WidgetOrder("system-stats");grid-column:span @WidgetSpan("system-stats")">
        <h5><i class="@(WidgetIcon("system-stats", "fa fa-users-gear"))"></i> @WidgetTitle("system-stats", "آمار سیستم")</h5>
        <div class="row">
        <div class="col-lg-3 col-6">
            <div class="small-box bg-info">
                <div class="inner">
                    <h3>@Model.UserCount</h3>
                    <p>کاربران</p>
                </div>
                <div class="icon"><i class="fa fa-users"></i></div>
                <a asp-area="Admin" asp-controller="Users" asp-action="Index" class="small-box-footer">
                    مشاهده کاربران <i class="fa fa-arrow-circle-left"></i>
                </a>
            </div>
        </div>

        <div class="col-lg-3 col-6">
            <div class="small-box bg-success">
                <div class="inner">
                    <h3>@Model.RoleCount</h3>
                    <p>نقش‌ها</p>
                </div>
                <div class="icon"><i class="fa fa-user"></i></div>
                <a asp-area="Admin" asp-controller="Roles" asp-action="Index" class="small-box-footer">
                    مشاهده نقش‌ها <i class="fa fa-arrow-circle-left"></i>
                </a>
            </div>
        </div>

        <div class="col-lg-3 col-6">
            <div class="small-box bg-warning">
                <div class="inner">
                    <h3>@Model.PermissionCount</h3>
                    <p>دسترسی‌ها</p>
                </div>
                <div class="icon"><i class="fa fa-key"></i></div>
                <a asp-area="Admin" asp-controller="Permissions" asp-action="Index" class="small-box-footer">
                    مشاهده دسترسی‌ها <i class="fa fa-arrow-circle-left"></i>
                </a>
            </div>
        </div>

        <div class="col-lg-3 col-6">
            <div class="small-box bg-danger">
                <div class="inner">
                    <h3>@Model.MenuCount</h3>
                    <p>منوها</p>
                </div>
                <div class="icon"><i class="fa fa-bars"></i></div>
                <a asp-area="Admin" asp-controller="Menus" asp-action="Index" class="small-box-footer">
                    مشاهده منوها <i class="fa fa-arrow-circle-left"></i>
                </a>
            </div>
        </div>
        @if (Model.ShowSystemSmsBalance)
        {
            <div class="col-lg-3 col-6">
                <div class="small-box bg-success-gradient">
                    <div class="inner">
                        @if (Model.SystemSmsBalance?.Success == true)
                        {
                            <h3 class="font-weight-bold">
                                @Model.SystemSmsBalance.BalanceAmount?.ToString("N0")
                            </h3>
                            <p>تومان</p>
                            <strong>
                                @Model.SystemSmsBalance.BalanceCount?.ToString("N2") عدد
                            </strong>
                        }
                        else
                        {
                            <p class="font-weight-bold text-danger">
                                دریافت اطلاعات اعتبار امکان‌پذیر نیست.
                            </p>
                        }
                    </div>
                    <div class="icon"><i class="fa fa-comment-sms"></i></div>
                    <a href="https://farazsms.com" class="small-box-footer" target="_blank">
                        سامانه پیامک <i class="fa fa-sms"></i>
                    </a>
                </div>
            </div>
        }
    </div>
}
</div>

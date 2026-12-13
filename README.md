# MyFirstCoreApp

**A Multi-Tenant Business Management and Accounting System built with ASP.NET Core 9**

MyFirstCoreApp is a modular business management application for companies that need to manage sales, purchasing, inventory, contacts, payments, banking, projects, and accounting in one system. It follows a layered architecture and uses tenant-aware data access so that each company operates within its own business data boundary.

The application includes Persian (Jalali) date and digit handling and a right-to-left user interface, while keeping the codebase organized into independently maintained business areas.

## Key Features

- **Multi-Tenancy** – Tenant-aware business data, company membership, and tenant-scoped operations.
- **Identity and Access Control** – Authentication, users, roles, permissions, and configurable navigation menus.
- **Contacts and Customer Portal** – Customer and supplier records, contact persons, and controlled invoice/account access through share links.
- **Invoicing** – Sales, purchase, pro forma, and return invoice workflows, configurable print settings, and fiscal-year-aware numbering.
- **Inventory and Warehousing** – Products and services, categories, units, multiple warehouses, stock movements, transfers, adjustments, balances, Kardex, and inventory reports.
- **Accounting** – Configurable hierarchical chart of accounts, journal transactions, fiscal years, opening balances, account balances, auxiliary dimensions, and accounting reports.
- **Payments and Banking** – Receipts and payments, cheque tracking, bank-to-bank transfers and fees, and bank financing with installments and payment allocations.
- **Project Management** – Projects, team members, stages, status history, project expenses, materials, and project reports.
- **Company Management** – Staff and position management.
- **Reporting and Printing** – Business reports and invoice documents using Stimulsoft Reports.
- **Persian / RTL Experience** – Right-to-left layouts and Persian date/number presentation.

## Functional Areas

### Accounting and Multi-Level Chart of Accounts

The accounting module supports a hierarchical chart of accounts rather than a flat list. Accounts are linked through parent-child relationships and can be browsed in a tree view.

The account coding structure is configurable per company. Each coding level can have its own title, code length, and default direct-posting policy. The accounting model stores each account's level, parent, nature, and whether direct posting is allowed.

The standard accounting hierarchy used by the application is:

1. **Group** – Top-level classification.
2. **کل (General / Control)** – Main accounts within a group.
3. **معین (Subsidiary)** – More detailed accounts under a general account.
4. **تفصیلی (Detail)** – Further breakdown for operational and analytical tracking.

For example, codes can be structured as `101`, `10101`, and `1010101`, depending on the configured code lengths. These are illustrative examples; each tenant can configure its own levels and code lengths.

Accounting capabilities include:

- Tree-based account browsing with expand/collapse and expand-all/collapse-all controls.
- Search by account code or title and filtering by level, nature, and direct-posting eligibility.
- Creating child accounts and editing account definitions.
- Account nature classification (debit, credit, or neutral).
- Controls that distinguish grouping accounts from accounts that accept direct journal postings.
- Tenant-specific coding settings and account chart templates.
- Auxiliary dimensions and values, including multiple auxiliary assignments on a transaction line.
- Journal transactions and transaction groups.
- Fiscal-year management and opening balances.
- Account balance, ledger, detailed, contact, and invoice-related reports.
- Legacy account reconciliation tools to map historical accounts into the new chart while preserving historical records.

Existing accounts and historical transaction relationships are treated as accounting data that must be reconciled carefully; the hierarchical chart is not intended to discard legacy history.

### Invoicing and Numbering

The invoicing area supports sales, purchase, pro forma, and return invoice types, with invoice details, line items, payment/receipt workflows, and printable documents.

Invoice numbering is configurable by tenant, fiscal year, and invoice type. Each numbering rule supports:

- A configurable prefix and suffix.
- A starting number and numeric padding length.
- Tokens such as `{YEAR}` and `{TYPE}` in the prefix.
- Separate sequences for each invoice type and fiscal year.
- Applying a display-number format to existing invoices without replacing the underlying numeric invoice number.

The formatted display number is kept separate from the internal numeric invoice number and from the accounting document number. This preserves compatibility with existing invoice references and accounting records.

Invoice print layouts are provided through Stimulsoft report templates, including standard and official invoice reports.

### Inventory and Warehousing

Inventory management includes:

- Product and service catalog, categories, units, images, and attributes.
- Product types and inventory-tracking configuration.
- A per-product setting for whether quantities may contain decimal values.
- Warehouse management and stock balances by warehouse.
- Stock receipts, issues, transfers, and adjustments.
- Inventory movement history (Kardex), dormant-stock views, and stock movement reports.
- Inventory analytics and company asset assignment.

The decimal-quantity setting allows products such as measured goods to use fractional quantities while products counted as whole units can retain whole-number quantity behavior.

### Payments, Cheques, and Banking

The banking area includes:

- Customer receipts and supplier payments.
- Payment allocation across invoices and payment history.
- Cheque registration, tracking, and history.
- Transfers between company bank accounts.
- Recording bank transfer fees.
- Configurable payment settings.
- Bank financing contracts, installments, payment allocations, and financing reports.
- SMS reminder dispatch records for cheque and financing installment workflows.

Bank financing is modeled separately from general loans so that financing-specific installments and payment allocations can be managed independently.

### Projects

The project management module is a user-facing module integrated into the application, not merely a domain-model placeholder.

It includes:

- Project creation, editing, details, status management, and deletion controls.
- Linking a project to an existing contact and assigning a project manager.
- Project members and responsibilities.
- Configurable project stages, assigned staff, planned dates, and stage status transitions.
- Waiting reasons and follow-up dates for blocked stages.
- Project and stage status history.
- Project expenses and expense payments.
- Project materials and project reports.
- Tenant validation and permission-based access.

Projects reuse the application's existing contacts and company staff rather than maintaining separate customer or employee records.

### Contacts, Company, and Administration

- Customer and supplier contact records with contact persons and contact numbers.
- Customer portal share links with controlled access.
- Company staff directory and position management.
- User, role, permission, and menu management.
- Tenant/company settings and operational capacity management.
- Configurable SMS settings.

### Dashboard and User Experience

The application includes dashboard and reporting components for presenting operational and financial information. The UI is designed for Persian/RTL usage and includes responsive layouts for desktop and mobile screens.

## Technology Stack

- C# and .NET 9
- ASP.NET Core MVC
- Entity Framework Core 9
- Microsoft SQL Server
- ASP.NET Core Identity
- Stimulsoft Reports
- HTML, CSS, JavaScript
- Bootstrap
- AG Grid for data grids

## Solution Architecture

The solution is separated into layers:

| Project | Responsibility |
|---|---|
| `MyFirstCoreApp.Domain` | Domain entities, enums, and core business concepts. |
| `MyFirstCoreApp.Application` | Application services, DTOs, requests, and abstractions. |
| `MyFirstCoreApp.Infrastructure` | Entity Framework Core persistence, configurations, and infrastructure services. |
| `MyFirstCoreApp` | ASP.NET Core MVC web application, Areas, controllers, and views. |
| `MyFirstCoreApp.Tests` | Automated tests. |

The web application is organized into business Areas, including:

- `Accounting`
- `Admin`
- `Banking`
- `Company`
- `Contacts`
- `Identity`
- `Inventory`
- `Invoicing`
- `Projects`
- `Tenancy`

## Getting Started

### Prerequisites

- .NET 9 SDK
- Microsoft SQL Server
- Visual Studio 2022 or another .NET-compatible IDE

### Setup

1. Clone the repository:

   ```bash
   git clone https://github.com/ahmadiamin/MyFirstCoreApp.git
   cd MyFirstCoreApp
   ```

2. Configure the SQL Server connection string in the application's configuration (for example, in the appropriate `appsettings*.json` file or through user secrets/environment variables).

3. Restore dependencies:

   ```bash
   dotnet restore MyFirstCoreApp.sln
   ```

4. Apply the Entity Framework Core migrations:

   ```bash
   dotnet ef database update --project MyFirstCoreApp.Infrastructure --startup-project MyFirstCoreApp --context ApplicationDbContext
   ```

   If the local EF tool is not installed globally, restore the repository's local tool manifest first:

   ```bash
   dotnet tool restore
   ```

5. Build the solution:

   ```bash
   dotnet build MyFirstCoreApp.sln -c Release
   ```

6. Run the web application:

   ```bash
   dotnet run --project MyFirstCoreApp
   ```

### Tests

Run the automated test suite with:

```bash
dotnet test MyFirstCoreApp.sln -c Release
```

Some SQL Server integration tests require the `MYFIRSTCOREAPP_TEST_SQLSERVER` environment variable to point to a dedicated test database. Configure it only when running those integration tests.

## Development Notes

- Keep business data tenant-scoped and validate cross-entity references against the current tenant.
- Preserve existing records and historical relationships when evolving accounting or invoicing structures.
- Add database schema changes through Entity Framework Core migrations.
- Keep business rules in the appropriate application/domain layers rather than embedding them only in MVC views.
- Maintain responsive layouts and Persian/RTL behavior when changing user interfaces.

## Project Status

The repository is under active development. Features documented above reflect modules and domain capabilities present in the current codebase; individual workflows may continue to evolve as the application is developed.

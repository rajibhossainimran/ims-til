# IMS – Project Plan

Inventory Management System backend. Same architecture as HRCMS: Clean Architecture + CQRS.

**Status:** Backend phases 0-6 and the frontend (`ims-frontend`) done. PDF is made by the browser print dialog and Excel by the frontend.

## 1. Structure

| Project | Responsibility | Depends on |
|---|---|---|
| `IMS.Domain` | Entities, enums, permission constants | nothing |
| `IMS.Application` | Commands, queries, DTOs, validators, interfaces | Domain |
| `IMS.Infrastructure` | EF Core + PostgreSQL, permission service, PDF/Excel/file storage | Application |
| `IMS.API` | Controllers, auth, middleware, startup | Application, Infrastructure |
| `tests/` | Unit tests (InMemory), integration tests (PostgreSQL container) | – |

Adding one feature always follows the same path (Category as the example):

1. `Domain/Entities/Catalog/Category.cs`
2. `Infrastructure/Persistence/Configurations/Catalog/CategoryConfiguration.cs`
3. `DbSet` in `IApplicationDbContext` and `ApplicationDbContext`
4. `Application/Features/Catalog/Categories/`: `CategoryDtos.cs`, `Commands/`, `Queries/`
5. `API/Controllers/Catalog/CategoriesController.cs` with `[RequirePermission(PermissionModules.Category, PermissionActions.View)]`
6. EF migration and handler tests

Conventions kept from HRCMS: `long` ids, `IMediator` in thin controllers, `{ success, message, data }` responses, camelCase JSON, enums as strings, validator beside its command, `PaginatedList<T>` for lists.

### Deliberate differences from HRCMS

| HRCMS | IMS | Reason |
|---|---|---|
| Raw-SQL table creation at startup beside migrations | EF migrations only | One source of schema truth |
| Some handlers throw plain `Exception` | `BadRequest` / `NotFound` / `ForbiddenAccess` exceptions | Plain `Exception` becomes HTTP 500 |
| Database error text returned to clients | Hidden outside Development | Information leak |
| CORS origins hardcoded in `Program.cs` | `Cors:AllowedOrigins` config | Changes without rebuild |
| `Npgsql.EnableLegacyTimestampBehavior` | Off, UTC everywhere | New database, no legacy data |
| `CreatedAt` / `CreatedBy` set by each handler | Set by `AuditableEntityInterceptor` | Cannot be forgotten |
| Older package versions | Patched versions | Build reported known vulnerabilities |

## 2. Stock rules

These apply to every module that moves stock.

1. **One posting service.** Only `IStockPostingService` changes stock. Balance and ledger rows are written in one transaction.
2. **The ledger is append-only.** Mistakes are corrected with a reversing entry, never an edit or delete.
3. **Stock never goes negative.** Checked in the handler, and enforced by a database `CHECK` constraint.
4. **Concurrent changes are safe.** Balance rows are locked during posting, in a fixed order by item id.
5. **No double posting.** Unique index on ledger source type + source line id + movement type, so one approval or receipt posts once.
6. **Nothing is lost in transit.** For every dispatched line: `dispatched = received + damaged + short + in transit`.
7. **Own store only.** Main Store needs `MAIN_STORE.VIEW`; a sub-store needs `SUB_STORE.VIEW` and assignment in `UserStore`, or `SUB_STORE.VIEW_ALL`.

### How each event moves stock

| Event | Main Store | In transit | Recipient store |
|---|---|---|---|
| Purchase approved | + qty | | |
| Issue dispatched | − qty | + qty | |
| Receipt: good quantity | | − good | + good |
| Receipt: damaged quantity | | − damaged | + damaged stock, cannot be issued |
| Receipt: short quantity | | − short | nothing; opens a shortage record |

**Short receipt.** Dispatched 12, received 10: the receiver enters 10 and a mandatory remark. The recipient gets 10. The missing 2 stay on an open shortage record, visible to the sender and in reports, until resolved as found/returned to sender, delivered later, or written off.

**Damaged stock.** Each store has separate `Good` and `Damaged` balances. Only `Good` can be issued or distributed. Damaged stock leaves by repair (back to `Good`), return or write-off, always through the ledger.

**Cost lots.** Every approved purchase line creates a lot with its own unit price. Ledger lines and balances carry the lot, so 10 pcs at 100 and 5 pcs at 104 stay separate and are valued as 1,520. A lot keeps its price when moved to a sub-store. Reports show one row per price, or one row per item with the summed value.

**Units, batch, expiry, serial.** Configured per item, off by default:

- Stock is always kept in the item's base unit. `ItemUnit` holds conversions, for example UTP cable: 1 Box = 305 Mtr.
- `TrackingMode`: `None`, `Batch` or `Serial`; `HasExpiry` is allowed with `Batch`.
- Batch items carry a batch on every ledger line. Serial items need one serial number per piece, and each serial has one current store and status.

A distribution takes stock out of the sub-store. The receiver confirms how much arrived, with shortage or damage remarks, but no stock is kept for the final receiver.

## 3. Workflow states

- **Purchase:** Draft → Submitted → Approved / Rejected / Returned. Returned can be edited and resubmitted. Approved is locked. The creator cannot approve their own purchase.
- **Stock issue and distribution, no approval needed:** Draft → Dispatched → PartiallyReceived → Received. Draft can be cancelled.
- **Stock issue and distribution, approval needed:** Draft → PendingApproval → Approved / Rejected / Returned, then Dispatched → PartiallyReceived → Received. Returned can be edited and resubmitted.
- **Discrepancy (short or damaged):** Open → Resolved, with remarks.

### Distribution approval by item category

| Category | Mark on sheet | Approval before distribution |
|---|---|---|
| Passive | P | No |
| Active | A | **Yes** |
| Admin | Admin | No |

- The rule is a flag on the category, `RequiresDistributionApproval`, seeded as above. It is not hardcoded on names, so a later change needs no code.
- If any line on a voucher needs approval, the whole voucher waits.
- The server decides from the items; the client cannot choose to skip approval. `dispatch` is refused without an approval when one is required.
- The rule is evaluated again at dispatch, in case an item's category changed after the draft.
- Approval does not move stock. Stock is deducted at dispatch, where availability is checked again.
- The requester cannot approve their own voucher. An approved voucher is locked. Remarks are mandatory on reject and return, and every action is kept in history.
- **Approvers are dynamic.** `ApprovalStep` (document type, step number, role) is configured by an admin; document types are Purchase, StockIssue and Distribution. Anyone holding the step role can act, steps run in order, and the steps are copied onto the voucher at submit so later configuration changes do not affect it. Submitting is refused if no step is configured.
- Nobody decides on a document they entered, edited or submitted, or on two steps of one submission. A super admin may act on any step within those limits.
- The person who dispatched a voucher cannot confirm its receipt.
- Moving an item to another category needs `ITEM.CHANGE_CATEGORY`, because it can remove the approval requirement.

## 4. Modules

| # | Module | Main entities | Features folder |
|---|---|---|---|
| – | Foundation | User, Role, Permission, Department, Store, UserStore, NumberSequence | `Auth`, `Identity`, `Organization` |
| 1 | Category & Item | Category, Item, Unit, ItemUnit | `Catalog` |
| 2 | Purchase | Supplier, Purchase, PurchaseItem, PurchaseDocument | `Purchasing/Suppliers`, `Purchasing/Purchases` |
| 3 | Purchase Approval | PurchaseApprovalHistory | `Purchasing/PurchaseApprovals` |
| 4 | Main Store | StockLot, StockBalance (store + item + lot + condition), StockLedgerEntry, ItemBatch, ItemSerial | `Inventory/MainStore`, `Inventory/StockLedger` |
| 5 | Stock Issue | StockTransfer, StockTransferItem | `Transfers` |
| 6 | Sub-Store | same stock tables, filtered by store | `Inventory/SubStores` |
| 7 | Distribution | the same transfer tables, type Distribution | `Transfers` |
| 8 | Receiver Confirmation | Receipt, ReceiptItem, ShortageResolution, DamageResolution | `Transfers` |
| 9 | Dashboard & Reports | none, read-only queries | `Dashboard`, `Reports` |

Design points:

- Main Store and sub-stores are both `Store` rows (`Main` / `Sub`), so modules 4 and 6 share one stock engine.
- Quantities are `decimal(18,3)`, unit prices `decimal(18,4)` (the current sheet has 11.955), totals `decimal(18,2)`.
- SKU, purchase reference and voucher numbers are unique in the database. Voucher numbers come from `NumberSequence`, for example `ISS-2026-000001`.
- Categories and items already in use are deactivated, not deleted.
- Invoices: PDF only, size limit, content checked, random stored name, downloaded through an authorised endpoint rather than public `/uploads`.
- Issue and Distribution both feed the single receiving flow in module 8.

### Monthly stock report

Replaces the paper sheet "মাসিক মজুদ গণনা – ফেব্রুয়ারি ২০২৬" (56 items, two pages). Every column comes from the ledger for the chosen month:

| Sheet column | Source in IMS |
|---|---|
| Item, UoM | Item and base unit |
| Purchased | Approved purchases in the month |
| Dhaka Cantonment, Mirpur, Jolshiri, Savar DOHS | One column per sub-store, generated from `Store`, so new sites appear automatically |
| Total Deployed, Deployed Total Price | Sum of the site columns; × lot price |
| In Store, In Store Total Price | Purchased − Deployed; × lot price |
| Unit Price | Lot price |
| Previous In Store Item, Total | Main Store balance at the start of the month; × lot price |

Added in IMS: closing balance (previous + purchased − deployed), damaged, short, in transit, and grand totals. The sheet keeps previous stock separate from In Store and has no closing balance.

The 4 sites are modelled as sub-stores. The sheet lists one unit price per item; its Previous In Store values are the opening stock candidates for import.

## 5. API outline

All under `/api`, all requiring login except `auth/login` and `auth/refresh`.

| Area | Endpoints |
|---|---|
| Auth | `POST auth/login`, `auth/refresh`, `auth/logout`, `auth/change-password`; `GET auth/me` |
| Admin | `users`, `roles`, `GET roles/permissions`, `departments`, `stores` |
| Catalog | CRUD `categories`, `items`, `units` |
| Approval setup | `GET` / `PUT approval-steps/{documentType}` |
| Purchasing | CRUD `suppliers`, `purchases`; `POST purchases/{id}/invoices`, `/submit`, `/approve`, `/return`, `/reject`; `GET purchases/pending-approval`, `purchases/{id}/history` |
| Inventory | `GET stores/{id}/stock`, `stores/{id}/stock/categories`, `stores/{id}/stock/items/{itemId}` (details by batch), `stores/{id}/ledger` |
| Issue, Distribution | `stock-issues` and `distributions`: list, create, update; `POST /{id}/submit`, `/approve`, `/return`, `/reject`, `/dispatch`, `/cancel`; `GET /{id}`, `/{id}/history`, `/pending-approval` |
| Receiving | `GET receiving?pending=`, `receiving/{id}`; `POST receiving/{id}/confirm`; `GET shortages`, `POST shortages/{id}/resolve`; `GET damaged-stock`, `POST damaged-stock/resolve` |
| Reporting | `GET dashboard`, `reports/monthly-stock?year=&month=`, `lookups` |

## 6. Build order

Each phase ends with migrations, handler tests and working Swagger endpoints.

| Phase | Scope | Done when |
|---|---|---|
| 0 | Login, refresh, users, roles, permission seed, departments, stores, audit log | A role without a permission gets 403 |
| 1 | Module 1 | Duplicate SKU is rejected |
| 2 | Modules 2 and 3 | A returned purchase can be resubmitted; self-approval is blocked |
| 3 | Module 4 and the posting service | Approval raises stock exactly once, also under parallel requests |
| 4 | Modules 5 and 8 (issue receiving) | Partial, short and damaged receipts all satisfy rule 6; an Active item cannot be dispatched unapproved, Passive and Admin can |
| 5 | Modules 6 and 7 | A sub-store user cannot see another store |
| 6 | Module 9 with PDF and Excel | Dashboard totals equal ledger totals |

Phase 3 tests run on real PostgreSQL (see README), because the InMemory provider has no locks or constraints.

## 7. Suggested roles

| Role | Main permissions |
|---|---|
| Super Admin | everything |
| Store Manager | catalog, suppliers, stock issue, main store |
| Purchase Officer | create and submit purchases |
| Approver | `PURCHASE.VIEW` (and later voucher view) plus being set as an approval step role; approving is not a separate permission |
| Sub-Store In-charge | own stock, receive, distribute |
| Receiver | confirm own receipts |
| Auditor | view and export only |

## 8. Decisions needed

Work can start on the defaults; those marked * are costly to change later.

| # | Question | Default |
|---|---|---|
| 1 | Purchase approval levels? | **Decided:** dynamic, role-wise steps |
| 2 | Short quantity? | **Decided:** receiver enters quantity and remark; a user with `SHORTAGE.RESOLVE` then chooses returned, delivered later or written off, in full or in parts |
| 3 | Separate damaged stock? | **Decided:** yes. Kept per store apart from good stock; for a distribution it goes to the sending sub-store |
| 4 | Multiple units per item? | **Decided:** optional per item |
| 5 | Same item bought at different prices? | **Decided:** kept as separate cost lots (e.g. 100 and 104), not averaged |
| 6 | Batch, expiry or serial? | **Decided:** optional per item |
| 7 | Opening stock? | **Decided:** entered once from the monthly audit Excel sheet (Excel import page or `--import-audit`): In Store + Previous to the Main Store, each site column to its sub-store. The monthly report shows it as previous stock, not as a purchase |
| 8 | Can departments request stock (requisition) first? | No, issue starts from Main Store |
| 9 | Returns from sub-store to Main Store? | Not in the module list; later phase |
| 10 | Minimum stock per item or per store? | Per item, for Main Store |
| 11 | Bangla in PDFs? | Yes; needs embedded Bengali fonts as in HRCMS |
| 12 | Meaning of "P" and "A" on the sheet? | **Decided:** item category Passive / Active; a third is Admin. Only Active needs distribution approval |
| 13 | Is site stock used up on arrival? | **Decided:** Main Store → sub-store stock → consumed |
| 13a | Number of stores? | **Decided:** one Main Store, sub-stores created dynamically |
| 14 | Where does the Active rule apply? | **Decided:** only stock issues (Main Store to sub-store). Distributions need no approval |
| 15 | Who approves Active items? | **Decided:** line by line. The admin keeps a list of approver users; the issuer picks one per voucher. At dispatch Passive and Admin lines leave, Active lines stay reserved (StockCondition.Reserved) until that person approves (they leave at once) or rejects (back to stock) |
| 17 | Which lot goes out first? | **Decided:** the person issuing selects the lot, no automatic FIFO |
| 18 | UTP 1 Box = 305 Mtr? | **Decided:** not set |
| 19 | Submit without invoice PDF? | **Decided:** allowed |
| 16 | ONU, media converter and SFP category? | **Decided:** Passive |

Check before production: the licence terms of MediatR 14 and QuestPDF for the company's revenue.

## 9. Items from the February 2026 sheet

56 items over two pages. The sheet numbers 55 twice (EPON OLT, Clamp Meter). Every row reconciles, and the deployed (477,464.675) and in-store (117,197.10) totals match the printed totals. The printed previous-stock total of 160,950 is FAT only; page 1 adds 46,908, making 207,858.

Category, confirmed by the project owner:

| Category | Serial |
|---|---|
| Active | 2-6, 28, 36 (UPS Bty), 40 (Set Top Box) |
| Admin | 37 Bag, 38 Leaflet, 39 Banner |
| Passive | 1, 7-27, 29-35, 41-55 (both 55s), including Money Receipt, ONU, media converter and SFP |

UoM `Pc` and `Pcs` are imported as one unit, `Pcs`. The full sheet is in `docs/data/stock-2026-02.csv`; phase 1 imports the items, phase 3 will use the prices and previous stock.

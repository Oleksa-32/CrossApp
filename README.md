# CrossApp

Наскрізний навчальний проєкт з дисципліни «Крос-платформене програмування».
Усі лабораторні роботи курсу — етапи розвитку цього одного репозиторію.

Студент: Грабань Олекса Андрійович, група ФЕІ-32.

## Архітектура

Залежності спрямовані **всередину** — до доменної моделі. Зовнішній шар знає про внутрішній, навпаки — ніколи
(перевіряють тести-«вартові» `*/ArchitectureTests.cs`, лабораторна 13):

```
Core            нічого з наших проєктів не використовує; жодного NuGet-пакета (домен, інтерфейси сховищ, доменні винятки)
Infrastructure  -> Core                  EF Core + SQLite: AppDbContext, міграції, EfOrderStore : IAsyncOrderStore
Contracts       нічого не використовує   HTTP-контракт: DTO запитів/відповідей, маршрут /api/v1/orders
Api             -> Core, Infrastructure, Contracts   Minimal API, мапінг DTO ↔ домен, ProblemDetails, DI (composition root)
Cli             -> Core                  консольний клієнт; працює з файлом JSON, а не з БД, тому Infrastructure не потрібна
Web             -> Contracts             Blazor-клієнт; дані — лише HTTP-запитами до Api
Core.Tests      -> Core;   Infrastructure.Tests -> Infrastructure;   Api.Tests -> Api;   Web.Tests -> Web (+ Api для контрактних тестів)
```

Інверсія залежностей: `Core.Abstractions.IAsyncOrderStore` оголошено в Core, реалізує його
`Infrastructure.EfOrderStore`, склеює `Api/Program.cs` викликом `builder.Services.AddOrderPersistence()`
(`src/Infrastructure/DependencyInjection.cs`). Заміна SQLite на PostgreSQL змінить лише Infrastructure і конфігурацію.

Міграції (DbContext — в Infrastructure, конфігурація й рядок підключення — у стартовому проєкті Api):

```bash
dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Api
dotnet ef database update --project src/Infrastructure --startup-project src/Api
```

## Структура solution

```
CrossApp/
  CrossApp.sln
  README.md
  .gitignore
  .editorconfig             єдиний стиль коду й severity аналізаторів (тиждень 13)
  Directory.Build.props     спільні LangVersion, Nullable, аналізатори, TreatWarningsAsErrors (тиждень 13)
  src/
    Core/                   бібліотека класів (net8.0;net10.0)
      Core.csproj
      DomainException.cs    порушення бізнес-правила (тиждень 8); з тижня 13 — база ієрархії → 409
      DomainValidationException.cs  дані порушують інваріант сутності, Field = "Lines[0].Quantity" → 400 (тиждень 13)
      DuplicateOrderException.cs    номер замовлення вже зайнятий → 409 (тиждень 13)
      EnvironmentInfo.cs    EnvironmentReport + EnvironmentInfo.Collect()
      Dto/                  record-типи формату даних (тиждень 3)
        ProductDto.cs       рядок прайса: Id, Name, Price, Note?
        CustomerDto.cs      клієнт: Id, Name, Email, Phone?
        ImportResult.cs     ImportResult<T>(Items, Errors) + статистика
        MixedImportResult.cs    два типи даних з одного файлу + помилки
        OrderDto.cs         OrderDto + OrderLineDto — формат зберігання замовлення (тиждень 4)
      Import/               розбір вхідних файлів (тиждень 3)
        ProductCsvImporter.cs   Load(path) + ParseLine(line) через switch expression
        ProductJsonImporter.cs  той самий ImportResult на System.Text.Json
        MixedCsvImporter.cs     різнорідні рядки за префіксом типу P / C
      Domain/               сутності з поведінкою та інваріантами (тиждень 4)
        Order.cs            замовлення: Create, CreateDraft (тиждень 13), AddLine, Confirm, Cancel, Revise, ToDto/FromDto; Total
        OrderLine.cs        рядок замовлення; створює і змінює лише Order
        OrderStatus.cs      Draft / Confirmed / Cancelled
        Product.cs          товар каталогу: Create, ChangePrice, ToDto/FromDto
        ProductCatalog.cs   ImportResult<ProductDto> → ImportResult<Product> (додаткові завдання)
      Configuration/        налаштування застосунку (тиждень 9)
        AppOptions.cs       AppOptions → Storage / Logging / Orders; StorageOptions.ResolveFullPath
      Abstractions/         контракти (тиждень 5)
        IOrderStore.cs      List / GetById / Add / Update / Remove
        INotificationSink.cs    одержувач сповіщень через конструктор (тиждень 6, додатково)
        IOrderImporter.cs       асинхронний контракт імпорту: LoadAsync(path, ct) (тиждень 8)
        IOrderStreamImporter.cs потоковий імпорт: IAsyncEnumerable<Order> (тиждень 8, додатково)
        IAsyncOrderStore.cs     асинхронний контракт сховища для Api: QueryAsync / GetByIdAsync / … (тиждень 10)
        OrderPageQuery.cs       сторінка + пошук над IQueryable, PagedResult<T> (тиждень 10, додатково)
      Storage/              реалізації сховищ (тиждень 5)
        InMemoryOrderStore.cs   словник у пам'яті, початкові дані через конструктор
        FileOrderStore.cs       кеш + JSON-файл, запис після кожної зміни; шлях — з конфігурації (тиждень 9)
        OrderJsonFile.cs        формат файлу колекції: camelCase, кирилиця без \uXXXX, атомарний запис (тиждень 9)
        CachingOrderStore.cs    декоратор над будь-яким IOrderStore (додаткове завдання)
        JsonOrderImporter.cs    async-читання JSON: FileStream(useAsync), DeserializeAsync (тиждень 8)
        ProgressReadStream.cs   відсоток прочитаного файлу для IProgress<int> (тиждень 8, додатково)
      Events/               дані доменних подій (тиждень 6)
        OrderChangeKind.cs  Created / LineAdded / Confirmed / Cancelled / Imported
        OrderChangedEventArgs.cs  OrderId, Kind, LinesCount, Total, Delta, At
      Services/
        OrderService.cs     CreateOrder / AddLine / Confirm / Cancel / Find / Search + event Changed;
                            ImportAsync / ImportStreamAsync / WithTimeoutAsync (тиждень 8)
      Reports/              звіти LINQ to Objects (тиждень 7)
        OrderReportRow.cs   record-DTO рядка звіту про замовлення (до тижня 13 — OrderRow)
        GroupSummary.cs     record-DTO групи: Key, Count, Total
        CustomerTotal.cs    record-DTO клієнта в топ-N
        ProductSales.cs     record-DTO товару: штук і виручка
        CustomerActivity.cs record-DTO GroupJoin клієнтів із замовленнями (додатково)
        CustomerOrderRow.cs record-DTO Join замовлень з іменами клієнтів (додатково)
        ReportService.cs    усі запити: фільтр, топ-N, GroupBy, агрегати, Join/GroupJoin
        EnumerableExtensions.cs  метод-розширення TopBy (додатково)
        ReportVariants.cs   варіанти звітів для вимірювань Stopwatch (додатково)
      SampleData.cs         10 товарів, 8 клієнтів, 20 замовлень за три місяці; Generate(100 000)
    Cli/                    консольний застосунок (net10.0)
      Cli.csproj            ProjectReference на Core, пакети конфігурації, UserSecretsId (тиждень 9)
      appsettings.json      базові налаштування — у git, без секретів (тиждень 9)
      appsettings.Development.json  детальніший лог (Debug)
      appsettings.Production.json   лог Warning, дані в LocalApplicationData
      AppConfiguration.cs   ConfigurationBuilder: json → json.{Env} → user-secrets → CROSSAPP_* → args
      AppLog.cs             консольний журнал з порогом Logging:MinimumLevel
      ExchangeCommands.cs   підкоманди config / export / import (тиждень 9)
      Samples.cs            шлях до вхідних прикладів від каталогу застосунку
      Program.cs            composition root + вибір режиму
      DomainDemo.cs         сценарії «успіх» і «порушення інваріантів» (тиждень 4)
      OrderScenario.cs      сценарій сервісу і сценарій відмови (тиждень 5)
      EventScenario.cs      підписники, відписка, відмова без події (тиждень 6, --events)
      ChangeLog.cs          формат рядка журналу і безпечний дозапис у файл (тиждень 6)
      ConsoleSink.cs        INotificationSink → консоль (тиждень 6, додатково)
      FileSink.cs           INotificationSink → logs/sink.log (тиждень 6, додатково)
      SinkScenario.cs       сценарій з одержувачем через конструктор (--sink-console / --sink-file)
      ReportCommands.cs     підкоманди report-* і вивід звітів (тиждень 7)
      DeferredScenario.cs   демо відкладеного виконання (report-deferred)
      BenchmarkScenario.cs  Stopwatch на 100 000 записів (report-bench, додатково)
      ImportCommand.cs      підкоманда import-orders: режими, таймаут, великий файл (тиждень 8)
      ConsoleProgress.cs    IProgress<int> → смуга відсотків у консолі (тиждень 8, додатково)
    Infrastructure/         EF Core + SQLite (net10.0, тиждень 11): Core → Infrastructure, а не навпаки
      Infrastructure.csproj ProjectReference на Core; Microsoft.EntityFrameworkCore.Sqlite, .Design
      Persistence/
        OrderRow.cs         моделі зберігання OrderRow 1:N OrderLineRow (не доменні сутності)
        AppDbContext.cs     DbSet-и + Fluent API: ключі, довжини, FK, Cascade, унікальний індекс, CHECK
        SqliteConnectionStrings.cs  ConnectionStrings:AppDb → абсолютний шлях від ContentRootPath
        SqliteUnicodeFunctions.cs   upper() з Unicode для пошуку кирилицею без урахування регістру
      DependencyInjection.cs  AddOrderPersistence (DbContext Scoped + EfOrderStore), InitializeOrderDatabase (тиждень 13)
      EfOrderStore.cs       IAsyncOrderStore на EF: AsNoTracking для читання, SaveChangesAsync для запису,
                            Row → Order лише через Order.Create / AddLine / Confirm / Cancel
      Migrations/           InitialCreate + AppDbContextModelSnapshot — у git
    Contracts/              спільний HTTP-контракт Api і Web (net10.0, тиждень 12, додаткове завдання 3) — без залежностей
      OrderResponse.cs      OrderResponse, OrderLineResponse, OrderTotalResponse, PagedResponse<T>, OrderStatuses
      SaveOrderRequest.cs   SaveOrderRequest + SaveOrderLineRequest (POST, PUT)
      OrderQuery.cs         маршрут api/v1/orders, ApiVersions, імена параметрів рядка запиту, ключі сортування OrderSortKeys
    Web/                    Blazor Web App, Interactive Server (net10.0, тиждень 12) — посилається лише на Contracts
      Program.cs            AddRazorComponents + AddInteractiveServerComponents, AddValidation,
                            AddHttpClient<OrdersApiClient> з Api:BaseUrl і Api:TimeoutSeconds
      appsettings.json      Api:BaseUrl = http://localhost:5080 (жодної адреси в .razor/.cs)
      Properties/launchSettings.json  профіль http: порт 5090, Development
      Contracts/            OrderFormModel (+ рядки, DataAnnotations, [ValidatableType]), ApiResult, ProblemResponse
      Services/             OrdersApiClient (типізований HttpClient), OrderListQuery (рядок запиту)
      Components/App.razor  глобальний InteractiveServerRenderMode(prerender: false)
      Components/Pages/     Home (порти, стан Api), Orders (список), OrderEdit (створення/редагування), NotFound
      Components/Shared/    ServerValidator (400 → поля форми), ConfirmDialog, StatusBadge, Formats
    Api/                    Minimal API (net10.0), друга точка входу поруч із Cli (тиждень 10)
      Api.csproj            Web SDK; ProjectReference на Contracts, Core і Infrastructure; OpenApi, Scalar, FluentValidation, EF Design
      Program.cs            composition root: AddOrderPersistence() з Infrastructure, міграції в Development,
                            camelCase, ProblemDetails (+ instance), обробники винятків, OpenAPI/Scalar у Development
      data/app.db           файл SQLite (створюється міграцією; у .gitignore)
      Mapping/OrderMapping.cs  домен ↔ DTO з src/Contracts (до тижня 13 — тека Api/Contracts)
      CorsPolicies.cs       політика "web": origin з Cors:WebOrigin (тиждень 12)
      Validation/           FluentValidation-валідатори + ValidationFilter<T> (AddEndpointFilter)
      Errors/               IExceptionHandler: 400 (тіло не розібралося), DomainExceptionHandler (400 / 409 за типом
                            доменного винятку), 500 без деталей
      Endpoints/OrderEndpoints.cs  MapGroup("/api/v1/orders"): GET, GET {id}, GET {id}/total, POST, PUT, DELETE, confirm, cancel;
                            немає запису → 404 Problem з title/detail
      Endpoints/ListOrdersQuery.cs  параметри page, pageSize, search, sort
      Properties/launchSettings.json  профіль http: порт 5080, Development
      appsettings.json      ConnectionStrings:AppDb, Orders:Currency; appsettings.Development.json — SQL у журналі
      Api.http              сценарій create → read → update → 400 → 409 → delete → 404
  tests/
    Core.Tests/             xUnit (net10.0), посилається лише на Core (тиждень 8)
      TestData.cs           фіксований набір замовлень і FakeTimeProvider
      FakeOrderImporter.cs  імпортери без диска і синхронний IProgress для тестів
      OrderServiceTests.cs  інваріанти, DomainException, подія, сума замовлення
      ReportServiceTests.cs звіти: Theory з порогами, детермінований топ-N, агрегати
      ImportTests.cs        async-імпорт, скасування, потік, таймаут, прогрес
      StorageOptionsTests.cs    побудова шляху до файлу даних (тиждень 9)
      FileOrderStoreTests.cs    формат файлу, кирилиця, атомарний запис, зіпсований JSON (тиждень 9)
      OrderPageQueryTests.cs    сторінки, пошук, сортування, Order.Revise (тиждень 10; до тижня 13 — AsyncOrderStoreTests)
      DomainValidationTests.cs  CreateDraft/Revise: DomainValidationException з полем, 400 vs 409 (тиждень 13)
      ArchitectureTests.cs      «вартовий»: Core без EF/ASP.NET/наших зовнішніх проєктів (тиждень 13, додатково)
    Api.Tests/              інтеграційні тести на WebApplicationFactory<Program> (тиждень 10, додатково)
      ApiFactory.cs         Api в пам'яті процесу, власний тимчасовий файл SQLite на кожну фабрику (тиждень 11)
      OrderEndpointsTests.cs    201 + Location, CRUD → 404, 400 / 409 / 415 / 500, OpenAPI лише в Development,
                                дані після «перезапуску» Api, UNIQUE → 409
      WebClientSupportTests.cs  CORS для origin Web, сортування sort, регресія дати createdAt (тиждень 12)
      ErrorContractTests.cs     однаковий ProblemDetails для 400/404/500, без stack trace у Production, camelCase (тиждень 13)
      DomainExceptionHandlerTests.cs  DomainValidationException → 400, DomainException → 409 (тиждень 13)
    Web.Tests/              xUnit (тиждень 12): OrdersApiClient на підставному HttpMessageHandler, модель форми,
                            контрактні тести Web ↔ Api в пам'яті (WebApplicationFactory + SQLite)
    Infrastructure.Tests/   xUnit на справжній SQLite (тиждень 11)
      EfOrderStoreTests.cs  міграції = модель, мапінг Row ↔ Order, статус рядком, дубль id, оновлення рядків,
                            каскадне видалення, пошук кирилицею, стабільні сторінки
      SqliteConnectionStringsTests.cs  відносний шлях від ContentRootPath, створення каталогу, :memory:
  data/
    sample.csv              13 рядків даних, з них 3 навмисно пошкоджені
    sample.json             той самий домен у JSON (додаткове завдання)
    mixed.csv               товари і клієнти в одному файлі (додаткове завдання)
    catalog.csv             каталог для перевірки інваріантів Product (тиждень 4)
    orders-import.json      17 замовлень для async-імпорту (тиждень 8)
    orders-broken.json      запис 3 з нульовою кількістю — «Дані відхилено» (тиждень 8)
```

Напрямок залежностей — див. розділ [«Архітектура»](#архітектура) вище: **Cli → Core**, **Api → Core**,
**Api → Infrastructure → Core** (тиждень 11), **Api → Contracts ← Web** (тиждень 12; Web не бачить ні Core, ні Infrastructure). Core не знає про Cli, тому
його згодом можна буде підключити до проєктів `Api` (тиждень 10) і Blazor-клієнта
(тиждень 12). Правило «жодної бізнес-логіки в Program.cs» діє з цієї лабораторної.

Файл сховища `data/orders.json` з'являється не в корені репозиторію, а поруч зі
зібраним застосунком (`src/Cli/bin/Debug/net10.0/data/`), бо шлях будується від
`AppContext.BaseDirectory`; з лабораторної 9 каталог і ім'я файлу задає конфігурація
(`Storage:DataPath`, `Storage:FileName`, змінна `CROSSAPP_DATA_PATH`). У git він не потрапляє — `bin/` ігнорується.
Так само поруч зі збіркою створюються журнали `logs/app.log`, `logs/sink.log` і
`logs/import-skipped.log` (тиждень 6).

## Імпорт даних (лабораторна 3)

```bash
dotnet run --project src/Cli -f net10.0 -- --import             # data/sample.csv за замовчуванням
dotnet run --project src/Cli -f net10.0 -- data/sample.json      # той самий домен у JSON
dotnet run --project src/Cli -f net10.0 -- --mixed                # товари і клієнти з одного файлу
dotnet run --project src/Cli -f net10.0 -- data/nope.csv         # повідомлення + код виходу 1
dotnet run --project src/Cli -f net10.0 -- --env                 # режим лабораторної 2
```

### Формат `data/sample.csv`

| Параметр | Значення |
|---|---|
| Роздільник | `;` (крапка з комою) |
| Колонки | `id;name;price` |
| Заголовок | допустимий, але не обов'язковий (рядок 1, що починається на `id`) |
| Кодування | UTF-8, задане явно в `File.ReadAllLines(path, Encoding.UTF8)` |
| Числа | `CultureInfo.InvariantCulture`, десятковий роздільник — крапка |
| Коментарі | рядки, що починаються з `#`, і порожні рядки пропускаються без помилки |

Роздільник `;` обрано свідомо: кома зустрічається і в назвах товарів, і як
десятковий роздільник в українській локалі, тому як роздільник колонок вона
ненадійна.

### Пошкоджені рядки

Три останні рядки файлу зіпсовані навмисно — це тестові дані, а не недбалість.
Кожен демонструє окрему гілку `switch expression` у `ParseLine`:

| Рядок | Вміст | Патерн, що спрацював | Повідомлення |
|---|---|---|---|
| 12 | `P-011;Підставка для ноутбука` | `{ Length: < 3 }` | очікую 3 колонки, отримав 2 |
| 13 | `P-012;Картридер SD;безкоштовно` | `[_, _, var price] when !decimal.TryParse(...)` | ціна 'безкоштовно' не є невід'ємним числом |
| 14 | `P-013;;560.00` | `["", _, _] or [_, "", _]` | ідентифікатор або назва порожні |

Імпорт не переривається на першій помилці: `Load` повертає
`ImportResult<ProductDto>` — прочитані записи **разом** із переліком помилок,
де кожна помилка містить номер рядка у файлі.

```
Завантажено записів: 10
  P-001  Ноутбук Lenovo IdeaPad 15          24999.00 грн
  ...
Пропущено рядків: 3
  ! рядок 12: очікую 3 колонки, отримав 2
  ! рядок 13: ціна 'безкоштовно' не є невід'ємним числом
  ! рядок 14: ідентифікатор або назва порожні
Підсумок: усього 13, прийнято 10, пропущено 3 (23.1 % помилок)
```

### record чи class

`ProductDto` і `CustomerDto` — `record`, бо це форма даних одного рядка файлу:
їх порівнюють за значеннями, копіюють через `with` і не змінюють після
створення. Сутності з поведінкою та інваріантами (`Order`, `OrderLine`)
з'являться на четвертому тижні в `Core/Domain` і будуть саме класами.

Знак `?` стоїть лише в `Note` і `Phone` — полях, значення яких у файлі справді
може не бути. Позначати nullable «про запас» шкідливо: кожне звернення до такого
поля потребуватиме зайвої перевірки, і підказка перетвориться на шум.

### Змішаний файл: два типи з одного проходу

`data/mixed.csv` містить рядки різних типів, які розрізняються **префіксом у
першій колонці**: `P` — товар, `C` — клієнт.

```
P;P-001;Ноутбук Lenovo IdeaPad 15;24999.00
C;C-001;Іван Петренко;ivan.petrenko@example.com;+380671234567
```

`MixedCsvImporter` розбирає такий файл одним `switch expression`, у якому
префікс — це **константний патерн на першій позиції патерна списку**:

```csharp
["P", var id, var name, var price] when decimal.TryParse(...) => new ParseProduct(...),
["C", var id, var name, var email, var phone]                 => new ParseCustomer(...),
["C", var id, var name, var email]                            => new ParseCustomer(...),
["P", ..] => new ParseFailed($"товар: очікую 4 колонки ..."),
[var tag, ..] => new ParseFailed($"невідомий префікс типу '{tag}'"),
```

Дві нові речі порівняно з основним завданням:

- **зріз `..`** — «будь-яка кількість решти елементів»: `["P", ..]` читається як
  «рядок починається з P, а що далі — неважливо». Це дає змогу відповісти
  «префікс правильний, але форма рядка не та» замість загального «невідомий тип»;
- **два різні типи результату з одного switch**: ієрархія `ParseOutcome`
  має три різновиди — `ParseProduct`, `ParseCustomer` і `ParseFailed`, а метод
  `Load` розводить їх по своїх списках патерном типу.

Клієнт приймається і з телефоном, і без нього — саме тому для нього дві гілки
різної довжини, а `Phone` у `CustomerDto` оголошено як `string?`.

Результат повертає `MixedImportResult(Products, Customers, Errors)`:
узагальнений `ImportResult<T>` тут не підходить, бо `T` мав би бути один, а
рядки файлу описують два різні типи.

```
Завантажено товарів: 5, клієнтів: 5
Пропущено рядків: 4
  ! рядок 12: товар: очікую 4 колонки (P;id;назва;ціна), отримав 3
  ! рядок 13: клієнт: ідентифікатор, ім'я або пошта порожні
  ! рядок 14: невідомий префікс типу 'W': очікую P або C
  ! рядок 15: товар: ціна 'задорого' не є невід'ємним числом
Підсумок: усього 14, прийнято 10, пропущено 4 (28.6 % помилок)
```

## Доменна модель (лабораторна 4)

```bash
dotnet run --project src/Cli -f net10.0 -- --domain                     # data/catalog.csv за замовчуванням
dotnet run --project src/Cli -f net10.0 -- --domain data/sample.csv     # каталог з іншого файлу
```

Record-типи з `Dto/` лишилися **форматом даних**: вони переносять значення між
файлом і програмою і нічого не гарантують. Правила живуть у класах `Core/Domain`:
об'єкт неможливо створити в некоректному стані або перевести в нього, а спроба
порушити правило закінчується винятком зі зрозумілим повідомленням.

| Сутність | Роль | Як змінюється стан |
|---|---|---|
| `Order` | замовлення клієнта, головна сутність | `AddLine`, `Confirm`, `Cancel` |
| `OrderLine` | рядок замовлення з ціною на момент продажу | лише через `Order.AddLine` |
| `Product` | товар каталогу | `ChangePrice` |

`Order` володіє своїми рядками: список `_lines` приватний, назовні віддається
`IReadOnlyList<OrderLine>` через `AsReadOnly()`, а фабрика `OrderLine.Create`
має модифікатор `internal` — з `Cli` створити рядок в обхід замовлення неможливо.
Ціна копіюється з `Product` у момент `AddLine`, тому `ChangePrice` у каталозі не
змінює суми вже оформленого замовлення.

Усі сутності мають приватний конструктор і статичну фабрику `Create`; жодна
властивість не має публічного `set`. Дата замовлення передається у `Create`
ззовні, а не береться з `DateTime.Now`.

### Інваріанти

| # | Правило | Виняток | Де перевіряється |
|---|---|---|---|
| 1 | Номер замовлення не порожній | `ArgumentException` | `Order.Create` |
| 2 | Ідентифікатор клієнта не порожній | `ArgumentException` | `Order.Create` |
| 3 | Дата створення задана | `ArgumentException` | `Order.Create` |
| 4 | Ідентифікатор і назва товару в рядку не порожні | `ArgumentException` | `OrderLine.Create` (з `Order.AddLine`) |
| 5 | Кількість у рядку більша за нуль | `ArgumentOutOfRangeException` | `OrderLine.Create`, `OrderLine.Increase` |
| 6 | Ціна в рядку не від'ємна | `ArgumentOutOfRangeException` | `OrderLine.Create` |
| 7 | Рядки додаються лише до чернетки | `InvalidOperationException` | `Order.AddLine` |
| 8 | Порожнє замовлення підтвердити не можна | `InvalidOperationException` | `Order.Confirm` |
| 9 | Допустимі лише переходи Draft → Confirmed, Draft → Cancelled, Confirmed → Cancelled | `InvalidOperationException` | `Order.Confirm`, `Order.Cancel` |
| 10 | Ідентифікатор товару не порожній і складається лише з літер, цифр і дефіса | `ArgumentException` | `Product.Create` |
| 11 | Назва товару не порожня | `ArgumentException` | `Product.Create` |
| 12 | Ціна товару не від'ємна (і при створенні, і при зміні) | `ArgumentOutOfRangeException` | `Product.Create`, `Product.ChangePrice` |
| 13 | Стан у DTO — один із Draft / Confirmed / Cancelled | `ArgumentException` | `Order.FromDto` |

Правило вибору типу винятку: `Argument*` — вхідне значення некоректне саме по
собі; `InvalidOperationException` — аргументи прийнятні, але операцію забороняє
поточний стан об'єкта. На десятому тижні Api перетворить їх на 400 і 409.

Кожен метод спершу виконує всі перевірки, а вже потім змінює поля: після будь-якої
відмови об'єкт лишається в попередньому стані.

### ToDto / FromDto

`Product.ToDto()` повертає `ProductDto` тижня 3, `Order.ToDto()` — новий
`OrderDto` з рядками `OrderLineDto`. Стан у `OrderDto` зберігається рядком, щоб
формат файлу не залежав від enum доменної моделі.

`FromDto` **не** викликає приватний конструктор напряму: `Product.FromDto` іде
через `Create`, а `Order.FromDto` відтворює життя замовлення — `Create`, потім
`AddLine` для кожного рядка, потім `Confirm` або `Cancel`. Тому пошкоджений файл
не відновить ні рядка з нульовою кількістю, ні підтвердженого порожнього замовлення.
Саме ці методи використає сховище п'ятого тижня.

### Вивід

```
=== Сценарій 1: успіх ===
O-001 клієнт C-001 від 2026-10-05 — чернетка, рядків 2, сума 27697.50 грн
  P-001  Ноутбук Lenovo IdeaPad 15          1 ×  24999.00 =   24999.00 грн
  P-002  Миша бездротова Logitech M330      3 ×    899.50 =    2698.50 грн
Після ChangePrice(799.00) і Confirm(): P-002 Миша бездротова Logitech M330 — 799.00 грн
O-001 клієнт C-001 від 2026-10-05 — підтверджене, рядків 2, сума 27697.50 грн
...
=== Сценарій 2: порушення інваріантів ===
  нульова кількість у рядку: ArgumentOutOfRangeException — Кількість товару P-002 у рядку має бути більшою за нуль (Parameter 'quantity') Actual value was 0.
  підтвердження порожнього замовлення: InvalidOperationException — Замовлення O-002 порожнє: підтвердити можна лише замовлення з рядками
  рядок у підтверджене замовлення: InvalidOperationException — Замовлення O-001 має стан «підтверджене»: додавати рядки можна лише в чернетці
  ...
Стан після всіх відмов:
  O-001 клієнт C-001 від 2026-10-05 — підтверджене, рядків 2, сума 27697.50 грн
```

Дванадцять спроб порушити правила — дванадцять винятків, і жодна не змінила
об'єкт: після всіх відмов `O-001` так само підтверджене, з двома рядками і тією
самою сумою.

Спроба обійти правила на рівні компілятора не збирається:

```
error CS0200: Property or indexer 'Product.Price' cannot be assigned to -- it is read only
error CS0200: Property or indexer 'Order.Status' cannot be assigned to -- it is read only
error CS1729: 'Order' does not contain a constructor that takes 3 arguments
error CS1061: 'IReadOnlyList<OrderLine>' does not contain a definition for 'Add'
```

Пошук `Console.` і `File.` у `src/Core/Domain` порожній: доменна модель не
залежить ні від консолі, ні від файлової системи, ні від `Cli`.

### Додаткові завдання

**1. Імпорт → сутності.** `ProductCatalog.FromImport(ImportResult<ProductDto>)`
повертає `ImportResult<Product>` — та сама ідея «дані + помилки», що й на тижні 3.
Помилки формату з імпортера переносяться як є, до них додаються записи, які
розібралися, але не пройшли інваріанти `Product`:

```
Сутностей створено: 4
Відхилено: 3
  ! рядок 7: ціна 'дорого' не є невід'ємним числом
  ! товар 'P 003': Ідентифікатор товару 'P 003' може містити лише літери, цифри та дефіс (Parameter 'id')
  ! товар 'p-002': ідентифікатор P-002 уже належить іншому товару
```

Перший рядок відхилив імпортер (формат), другий — сутність (інваріант), третій —
правило про два товари одночасно.

**2. Інваріант, що охоплює дві сутності.** «Ідентифікатор товару унікальний у
каталозі». Окремий `Product` про інших товарів не знає, тому перевірити це
правило в `Product.Create` неможливо: потрібен той, хто бачить увесь набір. Зараз
це `ProductCatalog`, на п'ятому тижні — сервіс, який перед додаванням запитає
сховище. Такі правила виносять у сервіс, бо сутність мала б інакше отримати доступ
до сховища, а домен перестав би бути незалежним від інфраструктури. Нормалізація
`ToUpperInvariant` тут важлива: `p-002` і `P-002` — той самий ключ.

**3. Явний стан-перелічування.** `OrderStatus { Draft, Confirmed, Cancelled }`
замість прапорця `IsConfirmed`; допустимі переходи описано одним switch expression
за кортежем `(Status, target)` у `Order.EnsureCanMoveTo` — усе, чого немає в
таблиці, заборонено.

## Сервісний шар (лабораторна 5)

```bash
dotnet run --project src/Cli -f net10.0                       # InMemoryOrderStore, після виходу дані зникають
dotnet run --project src/Cli -f net10.0 -- --file             # FileOrderStore, data/orders.json, дані накопичуються
dotnet run --project src/Cli -f net10.0 -- --file --cache     # те саме через декоратор CachingOrderStore
```

Доменна логіка не залежить від способу зберігання: сервіс працює з
**інтерфейсом** сховища, а яку реалізацію підставити, вирішує лише точка входу.

| Роль | Тип | Де |
|---|---|---|
| Контракт сховища | `IOrderStore` | `src/Core/Abstractions/IOrderStore.cs` |
| Реалізація в пам'яті | `InMemoryOrderStore` | `src/Core/Storage/InMemoryOrderStore.cs` |
| Файлова реалізація | `FileOrderStore` | `src/Core/Storage/FileOrderStore.cs` |
| Декоратор (додатково) | `CachingOrderStore` | `src/Core/Storage/CachingOrderStore.cs` |
| Сервіс | `OrderService` | `src/Core/Services/OrderService.cs` |
| Composition root | top-level `Program.cs` | `src/Cli/Program.cs` |

### Контракт `IOrderStore`

```csharp
public interface IOrderStore
{
    IReadOnlyList<Order> List();
    Order? GetById(string id);
    void Add(Order item);
    void Update(Order item);
    bool Remove(string id);
}
```

П'ять методів — рівно те, що потрібно сервісу, і нічого «про запас»: кожен
зайвий метод мусила б підтримувати кожна реалізація, включно з майбутньою БД.

- `Order?` — запису з таким id може не бути, і це нормальний результат пошуку.
- `IReadOnlyList<Order>` — зовнішній код не може змінити сховище в обхід `Add` / `Update` / `Remove`.
- `Add` кидає `InvalidOperationException` на дубль id, `Update` — на невідомий id.
  Однакова поведінка в обох реалізаціях — частина контракту, а не деталь реалізації.
- Ні `Flush`, ні `SaveToFile` у контракті немає: це специфіка файлу.

Агрегат зберігається як одне ціле: `GetById` повертає замовлення **разом із
рядками**, а окремого сховища для `OrderLine` немає.

### Дві реалізації

| | `InMemoryOrderStore` | `FileOrderStore` |
|---|---|---|
| Де дані | `Dictionary<string, Order>` | кеш у пам'яті + файл JSON |
| Скільки живуть | до виходу з програми | між запусками |
| Початкові дані | `IEnumerable<Order>? seed` у конструкторі (`SampleData.Orders()`, 20 зразків з тижня 7) | те, що є у файлі |
| Читання | зі словника | файл читається один раз, при першому зверненні |
| Запис | у словник | у кеш, потім `Flush()` — увесь файл після кожної зміни |
| Шлях | — | `AppContext.BaseDirectory/data/orders.json` |
| Формат | — | JSON-масив `OrderDto` з вкладеними `OrderLineDto`, `WriteIndented` |

Обидва словники порівнюють ключі через `StringComparer.OrdinalIgnoreCase`:
`Find("o-001")` і `Find("O-001")` знаходять те саме замовлення.

На диск ідуть DTO, а не сутності: `Order` має приватний конструктор і властивості
без `set`, серіалізувати його напряму незручно, а формат файлу не повинен
диктувати форму домену. Мапінг — `order.ToDto()` / `Order.FromDto(dto)` з
тижня 4. `FromDto` відтворює замовлення через `Create` → `AddLine` → `Confirm`,
тому пошкоджений файл не обходить інваріантів.

Фрагмент `data/orders.json` (кирилиця екранована як `Н…` — штатна поведінка
`System.Text.Json`, налаштуємо на тижні 9):

```json
[
  {
    "Id": "O-6B33F382",
    "CustomerId": "C-007",
    "CreatedOn": "2026-10-13T00:02:58.342071",
    "Status": "Confirmed",
    "Lines": [
      { "ProductId": "P-001", "ProductName": "Ноу...", "UnitPrice": 24999.00, "Quantity": 1 },
      ...
```

Якщо файл має старий формат, обірваний JSON або запис, що порушує інваріанти,
`FileOrderStore` загортає `JsonException` / `ArgumentException` /
`InvalidOperationException` у єдиний `InvalidDataException`, а `Cli` друкує:

```
Файл .../data/orders.json не вдалося прочитати: Замовлення O-6B33F382 порожнє: підтвердити можна лише замовлення з рядками
Видаліть .../data/orders.json і запустіть знову.
```

### Сервіс

```csharp
public sealed class OrderService(IOrderStore store, TimeProvider clock)
```

Обидва параметри первинного конструктора — абстракції: `IOrderStore` і
`TimeProvider` (вбудований у .NET 8 абстрактний «годинник»). Сервіс не містить
жодного `new …Store`, і слів «File» чи «Dictionary» в ньому немає.

| Операція | Що робить |
|---|---|
| `CreateOrder(customerId)` | id `O-` + 8 символів `Guid`, дата з `clock`; `Order.Create` → `store.Add` |
| `AddLine(orderId, product, qty)` | `Get` → `order.AddLine` → `store.Update` |
| `Confirm(orderId)` / `Cancel(orderId)` | `Get` → метод сутності → `store.Update` |
| `All()` / `Find(id)` | `store.List()` / `store.GetById(id)` |
| `Search(Func<Order, bool>)` | довільна умова (додаткове завдання 2) |

Розподіл перевірок без дублювання: інваріанти — у сутності (`Order.Create`,
`AddLine`, `Confirm`); унікальність id — у сховищі (`Add`); «запис не знайдено» —
у сервісі (`Get` через `?? throw`), бо для `Find` відсутність — нормальний `null`,
а для операції зміни — відмова.

### Схема залежностей

```
Cli (Program.cs) ──> OrderService ──> IOrderStore <── InMemoryOrderStore
       │                                   ^ ^─────── FileOrderStore
       │                                   └───────── CachingOrderStore ──> IOrderStore (будь-який)
       └── new … лише тут (composition root)
```

`Cli → OrderService → IOrderStore → InMemoryOrderStore | FileOrderStore`.
Стрілки від реалізацій ведуть **до** інтерфейсу: і сервіс, і сховища залежать від
абстракції (Dependency Inversion), а об'єкт сховища передається сервісу ззовні
через конструктор (Dependency Injection, вручну, без контейнера).

### Composition root

```csharp
bool useFile = args.Contains("--file", StringComparer.OrdinalIgnoreCase);
string dataPath = Path.Combine(AppContext.BaseDirectory, "data", "orders.json");

IOrderStore store = useFile
    ? new FileOrderStore(dataPath)
    : new InMemoryOrderStore(SampleData.Orders());
if (args.Contains("--cache", StringComparer.OrdinalIgnoreCase))
    store = new CachingOrderStore(store);
var service = new OrderService(store, TimeProvider.System);
```

Це єдине місце з конкретними класами: пошук `new [A-Za-z]*OrderStore` по `src`
знаходить лише ці рядки `Program.cs`. `Microsoft.Extensions.DependencyInjection`
не підключено — контейнер з'явиться на тижні 10 разом з Api.

### Вивід: пам'ять

```
Сховище: InMemoryOrderStore (у пам'яті)
Замовлень на старті: 20

=== Додати і змінити ===
CreateOrder("C-007") → O-77B58E7C
AddLine ×3, Confirm:
  O-77B58E7C клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
    P-001  Ноутбук Lenovo IdeaPad 15          1 ×  24999.00 =   24999.00 грн
    P-002  Миша бездротова Logitech M330      3 ×    899.50 =    2698.50 грн

=== Знайти за id ===
Find("o-77b58e7c") → O-77B58E7C клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
Find("O-404") → не знайдено (null — нормальний результат пошуку)

=== Список ===
  O-001 клієнт C-001 від 2026-09-01 — підтверджене, рядків 3, сума 27048.50 грн
  ...
  O-77B58E7C клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
Усього: 21
```

Повторний запуск знову починає з 20 зразків: створене замовлення зникло разом із процесом.

### Вивід: файл, два запуски поспіль

```
Сховище: FileOrderStore (.../src/Cli/bin/Debug/net10.0/data/orders.json)
Замовлень на старті: 0
...
Усього: 1
```

```
Сховище: FileOrderStore (.../src/Cli/bin/Debug/net10.0/data/orders.json)
Замовлень на старті: 1
...
=== Список ===
  O-6B33F382 клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
  O-04BAD002 клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
Усього: 2
```

Той самий сервіс, той самий сценарій — два різні режими роботи. Файл не
обнуляється: кожен запуск дописує одне замовлення.

### Сценарій відмови

```
=== Сценарій відмови ===
  Confirm("O-404"): помилка — Немає замовлення з id=O-404.
  AddLine("O-404", ...): помилка — Немає замовлення з id=O-404.
  AddLine у підтверджене замовлення: помилка — Замовлення O-77B58E7C має стан «підтверджене»: додавати рядки можна лише в чернетці
  AddLine з нульовою кількістю: помилка — Кількість товару P-002 у рядку має бути більшою за нуль (Parameter 'quantity') Actual value was 0.
  CreateOrder без клієнта: помилка — Замовлення O-91519A26: ідентифікатор клієнта обов'язковий (Parameter 'customerId')
  додати дубль id у сховище: помилка — Замовлення з id=O-77B58E7C уже існує.
Після відмов: O-77B58E7C клієнт C-007 від 2026-10-13 — підтверджене, рядків 2, сума 27697.50 грн
```

Винятки перехоплює `try/catch` у `Cli` (`OrderScenario.TryDo`) і друкує
повідомлення замість стека. Після всіх відмов замовлення не змінилося.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `grep -rn FileOrderStore src/Core` | лише `Storage/FileOrderStore.cs` |
| `grep -rn "Console\." src/Core` | порожньо |
| Два запуски з `--file` | 1, потім 2 замовлення — накопичення |
| Core без `FileOrderStore.cs` | `dotnet build src/Core/Core.csproj` — 0 помилок, `OrderService` не залежить від файлу |
| Тип параметра конструктора сервісу | `IOrderStore` — інтерфейс |
| `dotnet build` (net8.0 і net10.0) | 0 Warning(s), 0 Error(s) |

### Що зміниться на тижні 11 (БД)

З'явиться третя реалізація, наприклад `EfOrderStore(AppDbContext db) : IOrderStore`,
у якій `Add` / `Update` / `Remove` стануть операціями `DbSet<Order>` і
`SaveChanges()`, а `GetById` — запитом з `Include(o => o.Lines)`, бо агрегат має
завантажуватися з рядками. Знадобиться налаштування мапінгу (сутність з
приватними сетерами і полем `_lines`, або окремі entity-класи) і рядок
підключення. У composition root зміниться один вираз вибору реалізації.
`IOrderStore`, `OrderService`, `Order` і `OrderScenario` не змінюються.

### Додаткові завдання

**1. Декоратор `CachingOrderStore`.** Приймає будь-який `IOrderStore` у
конструкторі й реалізує той самий контракт. Читання (`List`, `GetById`, навіть
відсутній запис) кешуються, зміни спершу йдуть у внутрішнє сховище і лише після
успіху скидають кеш. Лічильники `Hits` / `Misses` показують ефект:

```
Сховище: CachingOrderStore → FileOrderStore (.../data/orders.json)
...
Кеш: влучань 6, промахів 8
```

Ні сервіс, ні сценарій про декоратор не знають — його додає один рядок у
composition root.

**2. Пошук з `Func<Order, bool>`.** `OrderService.Search(predicate)` фільтрує
`store.List()` за довільною умовою; сценарій шукає підтверджені замовлення на
суму понад 10 000 грн:

```csharp
service.Search(order => order.Status == OrderStatus.Confirmed && order.Total > 10000m);
```

## Доменні події (лабораторна 6)

```bash
dotnet run --project src/Cli -f net10.0 -- --events            # сховище в пам'яті
dotnet run --project src/Cli -f net10.0 -- --events --file     # те саме з FileOrderStore
cat src/Cli/bin/Debug/net10.0/logs/app.log                     # журнал подій
```

`OrderService` сповіщає зовнішній код про зміни подією `Changed`, але не знає,
хто і як ці сповіщення обробить. Зараз підписники — консоль і файл
`logs/app.log` у `Cli`; на тижні 10 підпишеться логер проєкту Api, на тижні 12 —
компонент Blazor, що оновлює таблицю замовлень. Core для цього не змінюється.

| Роль | Тип | Де |
|---|---|---|
| Вид зміни | `enum OrderChangeKind { Created, LineAdded, Confirmed, Cancelled }` | `src/Core/Events/OrderChangeKind.cs` |
| Дані події | `OrderChangedEventArgs : EventArgs` | `src/Core/Events/OrderChangedEventArgs.cs` |
| Видавець | `OrderService.Changed` + `OnChanged` | `src/Core/Services/OrderService.cs` |
| Підписники, відписка, журнал | `EventScenario`, `PrepareLogPath` | `src/Cli/EventScenario.cs`, `src/Cli/Program.cs` |

### Які зміни — події

Подією є кожна успішна операція, що змінює замовлення: створення, додавання
рядка, підтвердження, скасування. Саме вони змінюють те, що бачить користувач
(суму, кількість рядків, стан). Читання (`Find`, `All`, `Search`) подій не дає.
`OrderChangedEventArgs` несе `OrderId`, `Kind`, `LinesCount`, `Total` (нова
сума), `Delta` (на скільки змінилася сума) і `At`. `At` береться з
`TimeProvider` сервісу, а не з `DateTimeOffset.Now`, щоб тести тижня 8 могли
перевірити й час.

### Оголошення і підняття

```csharp
public event EventHandler<OrderChangedEventArgs>? Changed;

private void OnChanged(Order order, OrderChangeKind kind, decimal delta) =>
    Changed?.Invoke(this, new OrderChangedEventArgs(
        order.Id, kind, order.Lines.Count, order.Total, delta, _clock.GetLocalNow()));

public Order AddLine(string orderId, Product product, int quantity)
{
    Order order = Get(orderId);
    decimal totalBefore = order.Total;
    order.AddLine(product, quantity);   // якщо інваріант кине виняток — події не буде
    _store.Update(order);
    OnChanged(order, OrderChangeKind.LineAdded, order.Total - totalBefore);
    return order;
}
```

`OnChanged` стоїть останнім рядком перед `return`: після інваріантів сутності
і після запису в сховище. Якщо впав будь-який із цих кроків, сповіщення немає.

### Підписники

```csharp
void OnOrderChanged(object? sender, OrderChangedEventArgs e)
{
    string line = ChangeLog.Format(e);   // "{e.At:HH:mm:ss} {e.Kind,-9} {e.OrderId} {e.Delta,10:+0.00;-0.00} → сума …"
    Console.WriteLine(line);
    ChangeLog.TryAppend(logPath, line);  // помилку диска перехоплено, операція сервісу не ламається
}

service.Changed += OnOrderChanged;          // 1: журнал (локальна функція)
service.Changed += (_, _) => changes++;     // 2: лічильник (лямбда із замиканням)
```

Шлях журналу будує `Program.PrepareLogPath("app.log")`:
`Path.Combine(AppContext.BaseDirectory, "logs", "app.log")` і
`Directory.CreateDirectory(...)`. Кожен запуск дописує рядок `--- запуск … ---`.

### Вивід

```
Сховище: InMemoryOrderStore (у пам'яті)
Журнал: .../src/Cli/bin/Debug/net10.0/logs/app.log

=== Підписка: журнал (локальна функція), потім лічильник (лямбда) ===
00:11:37 Created   O-3FD12257      +0.00 → сума 0.00 грн, рядків 0
00:11:37 LineAdded O-3FD12257  +24999.00 → сума 24999.00 грн, рядків 1
00:11:37 LineAdded O-3FD12257   +1799.00 → сума 26798.00 грн, рядків 2
Подій отримано: 3
Порядок: журнал під час останньої події бачив лічильник = 2, лямбда збільшила його вже після журналу

=== Сценарій відмови: виняток є, рядка події немає ===
  AddLine з нульовою кількістю: помилка — Кількість товару P-002 у рядку має бути більшою за нуль (Parameter 'quantity') Actual value was 0.
  AddLine("O-404", ...): помилка — Немає замовлення з id=O-404.
  Confirm("O-404"): помилка — Немає замовлення з id=O-404.
Подій отримано: 3 (нових після відмов: 0)

=== Відписка: service.Changed -= OnOrderChanged ===
Подій отримано: 4 (+1 лише від лямбди-лічильника)
Дані змінилися: O-3FD12257 клієнт C-012 від 2026-10-20 — підтверджене, рядків 2, сума 26798.00 грн
Після «-= (_, _) => changes++» і Cancel: 5 — лічильник досі підписаний

=== Func замість події: Search(order => order.Total < 2000) ===
  O-007 клієнт C-002 від 2026-09-25 — чернетка, рядків 1, сума 1799.00 грн
  O-010 клієнт C-004 від 2026-10-07 — чернетка, рядків 0, сума 0.00 грн
  O-015 клієнт C-003 від 2026-10-27 — скасоване, рядків 0, сума 0.00 грн
  O-018 клієнт C-005 від 2026-11-08 — чернетка, рядків 1, сума 249.90 грн
  O-020 клієнт C-006 від 2026-11-16 — скасоване, рядків 1, сума 899.50 грн
Знайдено: 5
```

`logs/app.log` після запуску:

```
--- запуск 2026-10-20 00:11:37 ---
00:11:37 Created   O-3FD12257      +0.00 → сума 0.00 грн, рядків 0
00:11:37 LineAdded O-3FD12257  +24999.00 → сума 24999.00 грн, рядків 1
00:11:37 LineAdded O-3FD12257   +1799.00 → сума 26798.00 грн, рядків 2
```

Підтвердження і скасування після `-=` у журнал не потрапили, хоча стан
замовлення змінився. Рядок `-= (_, _) => changes++` підписку не знімає: нова
лямбда є іншим екземпляром делегата, тому `Cancel` знову збільшив лічильник.

### Подія чи прямий виклик логера

Якби сервіс сам викликав логер, Core залежав би від конкретного способу виводу:
кожен новий одержувач (логер Api, таблиця Blazor) вимагав би правки й
перекомпіляції `OrderService`. Подія перевертає залежність: Core лише каже
«замовлення змінилося», а `Cli`, Api чи Blazor підписуються самі. Друге:
у тесті достатньо підписатися лямбдою і перевірити отримані `OrderChangedEventArgs`,
без підміни консолі чи читання файлу. Ціна — обробники викликаються синхронно,
по черзі, і виняток в одному з них зупинить наступні та дійде до того, хто
викликав операцію сервісу.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `grep -rn "Console\|logs" src/Core` | порожньо |
| Кожна успішна операція | рівно один рядок журналу / +1 до лічильника |
| Операція з порушеним інваріантом або неіснуючим id | помилка є, рядка події немає, лічильник не змінився |
| Після `-= OnOrderChanged` | журнал мовчить, дані змінюються |
| `Changed` | `public event EventHandler<OrderChangedEventArgs>?`, не поле делегата |
| `Func` у сигнатурі | `OrderService.Search(Func<Order, bool> predicate)` |
| `dotnet build` (net8.0 і net10.0) | 0 Warning(s), 0 Error(s) |

### Додаткові завдання

**1. `INotificationSink` замість події.** Контракт `Core/Abstractions/INotificationSink.cs`
з одним методом `void Notify(OrderChangedEventArgs change)`; реалізації
`ConsoleSink` і `FileSink(path)` лежать у `Cli`, бо Core не знає про консоль і
файли. Cli передає одержувача сервісу через конструктор — ручний DI, як сховище
на тижні 5:

```csharp
public sealed class OrderService(IOrderStore store, TimeProvider clock, INotificationSink? sink = null)

INotificationSink? sink = (sinkToFile, sinkToConsole) switch
{
    (true, _) => new FileSink(PrepareLogPath("sink.log")),
    (_, true) => new ConsoleSink(),
    _ => null
};
var service = new OrderService(store, TimeProvider.System, sink);
```

```bash
dotnet run --project src/Cli -f net10.0 -- --sink-console    # сповіщення в консоль
dotnet run --project src/Cli -f net10.0 -- --sink-file       # сповіщення в logs/sink.log
```

```
Одержувач сповіщень (через конструктор): ConsoleSink (консоль)

=== Операції ===
12:29:15 Created   O-94FCD2BD      +0.00 → сума 0.00 грн, рядків 0
12:29:15 LineAdded O-94FCD2BD  +24999.00 → сума 24999.00 грн, рядків 1
12:29:15 LineAdded O-94FCD2BD   +1799.00 → сума 26798.00 грн, рядків 2
12:29:15 Confirmed O-94FCD2BD      +0.00 → сума 26798.00 грн, рядків 2

=== Сценарій відмови: виняток є, сповіщення немає ===
  AddLine у підтверджене замовлення: помилка — Замовлення O-94FCD2BD має стан «підтверджене»: додавати рядки можна лише в чернетці
```

| | Подія `Changed` | `INotificationSink` через конструктор |
|---|---|---|
| Скільки одержувачів | 0…N | один (або `null`) |
| Коли задається | будь-коли, `+=` / `-=` | один раз, під час створення сервісу |
| Відписка | `-=` | немає; лише новий сервіс |
| Залежність сервісу | лише від `EventArgs` | від інтерфейсу `INotificationSink` |
| Видно з конструктора | ні | так — залежність явна |
| Тест | підписатися лямбдою | передати фейковий sink |
| Підходить для | сповіщень «кому цікаво» (UI, лог) | обов'язкової дії, без якої операція неповна |

Обидва варіанти зберігають головне: Core не знає, куди йде повідомлення.
Подія гнучкіша для випадкових підписників (таблиця Blazor з'являється і зникає
разом зі сторінкою), sink — для одного обов'язкового одержувача, якого
DI-контейнер тижня 10 підставить сам.

**2. `Action<string>` у методі імпорту.** `ProductCsvImporter.Load(path, Action<string>? onSkipped = null)`
і так само `ProductJsonImporter.Load` викликають `onSkipped` для кожного
пропущеного рядка. Core лише повідомляє; Cli передає лямбду, що пише звіт у
`logs/import-skipped.log`:

```csharp
Action<string> reportSkipped = reason => ChangeLog.TryAppend(skippedReportPath, reason);
ImportResult<ProductDto> result = ProductCsvImporter.Load(path, reportSkipped);
```

```
--- імпорт .../data/sample.csv 2026-10-20 12:29:19 ---
рядок 12: очікую 3 колонки, отримав 2
рядок 13: ціна 'безкоштовно' не є невід'ємним числом
рядок 14: ідентифікатор або назва порожні
```

Тут `Action`, а не `Func`: від викликача відповідь не потрібна, і не подія:
одержувач потрібен лише на час одного виклику `Load`, підписуватися назавжди
немає на що (метод статичний).

**3. Чому async-обробник події — це `async void` і чим це небезпечно.**
Делегат `EventHandler<T>` повертає `void`, тому асинхронний обробник можна
записати лише як `service.Changed += async (_, e) => await SaveAsync(e);` — це
`async void`. Наслідки:

- `Changed?.Invoke` не чекає завершення: керування повертається сервісу на
  першому `await`, і операція вважається завершеною, хоча запис ще триває;
  порядок обробників перестає бути гарантованим.
- Винятку після `await` нікуди повернутися: `Task` немає, `try/catch` навколо
  операції сервісу його не зловить. Виняток іде в `SynchronizationContext`, а в
  консолі — у пул потоків, і це аварійно завершує процес.
- Тест не може дочекатися обробника: `await` на `async void` неможливий.

Тому в async-обробнику весь код загортають у `try/catch`, а коли результат
справді треба дочекатися, замість події беруть `Func<OrderChangedEventArgs, Task>`
або асинхронний інтерфейс на кшталт `Task NotifyAsync(...)` (детально — тиждень 8).

**Безпечний підписник.** Обробник викликається синхронно всередині операції
сервісу, тож виняток у ньому зламав би вже успішну операцію і зупинив би
наступних підписників. Тому запис у файл іде через `ChangeLog.TryAppend`, що
перехоплює `IOException` / `UnauthorizedAccessException`. Перевірка: файл
`logs/app.log` лише для читання (`chmod 444`) — програма друкує
`! не вдалося записати в …/app.log: Access … is denied.`, а сценарій
доходить до кінця з кодом виходу 0.

## Звіти через LINQ (лабораторна 7)

```bash
dotnet run --project src/Cli -f net10.0 -- report-top          # топ-5 клієнтів за сумою
dotnet run --project src/Cli -f net10.0 -- report-expensive    # замовлення дорожчі за 10 000 грн
dotnet run --project src/Cli -f net10.0 -- report-groups       # групування за станом
dotnet run --project src/Cli -f net10.0 -- report-months       # виручка за місяцями
dotnet run --project src/Cli -f net10.0 -- report-sum          # кількість, виручка, середній чек, максимум
dotnet run --project src/Cli -f net10.0 -- report-deferred     # демо відкладеного виконання
dotnet run --project src/Cli -f net10.0 -- report-groups --file    # ті самі звіти над FileOrderStore
dotnet run --project src/Cli -f net10.0 -- report-sum --empty      # порожнє сховище — без винятку
dotnet run --project src/Cli -f net10.0 -- report                  # перелік підкоманд
```

Варіант «Замовлення»: топ-5 клієнтів за сумою, замовлення дорожчі за N,
групування за станом і за місяцем, середній чек і максимальне замовлення.

| Роль | Тип | Де |
|---|---|---|
| Рядок звіту про замовлення | `record OrderReportRow(Id, CustomerId, CreatedOn, Status, LinesCount, Total)` | `src/Core/Reports/OrderReportRow.cs` |
| Підсумок групи | `record GroupSummary(Key, Count, Total)` | `src/Core/Reports/GroupSummary.cs` |
| Підсумок клієнта / товару | `record CustomerTotal`, `record ProductSales` | `src/Core/Reports/` |
| Усі запити | `static class ReportService` | `src/Core/Reports/ReportService.cs` |
| Підкоманди і вивід | `ReportCommands`, `DeferredScenario`, `BenchmarkScenario` | `src/Cli/` |

Звіти лежать у Core і приймають `IEnumerable<Order>`, а не сховище: це чисті
функції, які однаково працюють над `InMemoryOrderStore`, `FileOrderStore` чи
100 000 згенерованих записів. Повертають `IReadOnlyList<DTO>` — уже готовий
список, тому повторний `Count` у Cli нічого не перераховує. Звіти не знають про
`Console`, а в `Program.cs` немає жодного `Where` чи `GroupBy`: він лише
передає підкоманду в `ReportCommands`.

### Перелік запитів

| Метод | Питання | Оператори |
|---|---|---|
| `ExpensiveOrders(source, threshold)` | Які замовлення дорожчі за N? | `Where`, `OrderByDescending`, `ThenBy`, `Select` → `OrderRow` |
| `TopCustomers(source, n)` | Які клієнти принесли найбільше грошей? | `Where`, `GroupBy`, `Count`, `Sum`, `TopBy` |
| `TopOrders(source, n)` | Які замовлення найбільші? | `TopBy` (`OrderByDescending` + `ThenBy` + `Take`), `Select` |
| `ByStatus(source)` | Скільки замовлень і на яку суму в кожному стані? | `GroupBy`, `Select` → `GroupSummary`, `OrderByDescending`, `ThenBy` |
| `ByMonth(source)` | Яка виручка за кожен місяць? | `Where`, `GroupBy` за кортежем `(Year, Month)`, `OrderBy`, `Select` |
| `TopProducts(source, n)` | Які товари продаються на найбільшу суму? | `Where`, `SelectMany`, `GroupBy`, `First`, `Sum`, `TopBy` |
| `Totals(source)` | Скільки підтверджених, виручка, середній чек, найбільше замовлення? | `Where`, `Select`, `ToList`, `Sum`, `Average`, `Max` |
| `ByStatusQuery(source)` | те саме, що `ByStatus` (додатково 3) | синтаксис запитів `from … group … into … orderby … select` |
| `CustomerActivity(customers, orders)` | Скільки замовлень у кожного клієнта довідника, включно з тими, хто нічого не замовив? (додатково 1) | `GroupJoin`, `Count`, `Where`, `Sum`, `OrderByDescending`, `ThenBy` |
| `OrdersWithCustomers(customers, orders, threshold)` | Чиї замовлення дорожчі за N — з іменами? (додатково 1) | `Where`, `Join`, `OrderByDescending`, `ThenBy` |

Гроші приносять лише підтверджені замовлення, тому `TopCustomers`, `ByMonth`,
`TopProducts` і `Totals` спершу відбирають `Status == Confirmed`. Фільтр стоїть
**перед** групуванням і сортуванням: сортувати й групувати зайві елементи
дорожче (виміряно нижче).

### GroupBy з проєкцією

```csharp
public static IReadOnlyList<GroupSummary> ByStatus(IEnumerable<Order> source) =>
    source.GroupBy(order => order.Status.ToString())
          .Select(g => new GroupSummary(g.Key, g.Count(), g.Sum(order => order.Total)))
          .OrderByDescending(summary => summary.Total).ThenBy(summary => summary.Key, StringComparer.Ordinal)
          .ToList();
```

`GroupBy` розкладає замовлення на групи за значенням ключа (рядком стану, а не
посиланням на об'єкт). У `Select` приходить уже група: `g.Key` — значення ключа
(`"Confirmed"`), `g.Count()` — кількість замовлень у групі, `g.Sum(...)` — сума
полів її елементів. Після `Select` кожен елемент — `GroupSummary`, і
`OrderByDescending` сортує готові підсумки. `ByMonth` групує за кортежем
`(order.CreatedOn.Year, order.CreatedOn.Month)` — кортежі порівнюються за
значенням, тому всі вересневі замовлення потрапляють в одну групу.

### Чому DTO, а не Order

`OrderRow` фіксує форму рядка звіту: шість полів, стан рядком, як в `OrderDto`.
`Order` має поведінку (`AddLine`, `Confirm`), список рядків і обчислювану суму —
віддавши його назовні, звіт дозволив би викликачу змінити замовлення і прив'язав
би відповідь Api (тиждень 10) до внутрішньої будови сутності. Проєкція описана
в одному місці, `ReportService.ToRow`: зміниться сутність — зміниться лише цей метод.

### Топ-N зі стабільним порядком

```csharp
source.OrderByDescending(keySelector).ThenBy(tieBreaker, StringComparer.Ordinal).Take(n);
```

Другий ключ — унікальний id, порівняний `Ordinal`, тому порядок не залежить ні
від порядку елементів у словнику сховища, ні від мови ОС. Два запуски
`report-top` дають побайтно однаковий вивід (перевірено порівнянням рядків).

### Вивід

```
> report-top
Топ-5 клієнтів за сумою підтверджених замовлень:
  C-006  замовлень:   2   сума:   63127.78 грн
  C-001  замовлень:   3   сума:   51759.80 грн
  C-002  замовлень:   3   сума:   46688.90 грн
  C-007  замовлень:   1   сума:   27248.00 грн
  C-003  замовлень:   1   сума:   11748.90 грн

> report-orders
Топ-5 замовлень за сумою:
  O-008  C-006  2026-09-29 Confirmed  рядків  2   56397.98 грн
  O-019  C-002  2026-11-12 Confirmed  рядків  2   32889.90 грн
  O-017  C-007  2026-11-04 Confirmed  рядків  2   27248.00 грн
  O-001  C-001  2026-09-01 Confirmed  рядків  3   27048.50 грн
  O-004  C-001  2026-09-13 Confirmed  рядків  2   19561.80 грн

> report-expensive
Замовлення дорожчі за 10000 грн:
  O-008  C-006  2026-09-29 Confirmed  рядків  2   56397.98 грн
  O-019  C-002  2026-11-12 Confirmed  рядків  2   32889.90 грн
  O-017  C-007  2026-11-04 Confirmed  рядків  2   27248.00 грн
  O-001  C-001  2026-09-01 Confirmed  рядків  3   27048.50 грн
  O-004  C-001  2026-09-13 Confirmed  рядків  2   19561.80 грн
  O-009  C-003  2026-10-03 Confirmed  рядків  2   11748.90 грн
  O-002  C-002  2026-09-05 Confirmed  рядків  1   11499.00 грн

> report-groups
Замовлення за станом:
  Confirmed  замовлень:  12   сумарно:  207222.97 грн
  Cancelled  замовлень:   4   сумарно:   11990.39 грн
  Draft      замовлень:   4   сумарно:    6798.70 грн

> report-months
Виручка за місяцями (підтверджені замовлення):
  2026-09    замовлень:   5   сумарно:  117706.98 грн
  2026-10    замовлень:   5   сумарно:   29378.09 грн
  2026-11    замовлень:   2   сумарно:   60137.90 грн

> report-products
Топ-5 товарів за виручкою:
  P-001  Ноутбук Lenovo IdeaPad 15           4 шт   99996.00 грн
  P-006  Навушники Sony WH-1000XM4           4 шт   45996.00 грн
  P-004  Монітор Dell P2422H 24"             3 шт   23672.70 грн
  P-005  SSD Samsung 980 1TB                 3 шт    9599.97 грн
  P-003  Клавіатура механічна Keychron K2    2 шт    8500.00 грн

> report-sum
  підтверджених 12, виручка 207222.97 грн, середній чек 17268.58 грн, макс 56397.98 грн
```

Перед кожним звітом друкується рядок `Сховище: …` — видно, над яким джерелом
працює запит. Невідома підкоманда друкує перелік і завершується з кодом 1.

### Порожнє джерело

`Average` і `Max` для `decimal` на порожній послідовності кидають
`InvalidOperationException`, `Sum` і `Count` повертають 0. `Totals` перевіряє
`totals.Count == 0` і повертає кортеж нулів, не доходячи до `Average`:

```
> report-sum --empty
  підтверджених 0, виручка 0.00 грн, середній чек 0.00 грн, макс 0.00 грн
> report-expensive --empty
Замовлення дорожчі за 10000 грн:
  (порожньо)
```

Прапорець `--empty` змінює лише composition root:
`new InMemoryOrderStore(empty ? [] : SampleData.Orders())`. Без винятку
відпрацьовують усі підкоманди.

### Відкладене виконання

```
> report-deferred
Запит побудовано, умову перевірено разів: 0
Дорожчих за 10000 до змін: 7 (перевірок: 20)
Дорожчих за 10000 після source.Add: 8 (перевірок: 41)
Після source.Clear(): query.Count() = 0, у знімку лишилось: 8
snapshot.Count — властивість: перевірок після ToList не додалося (0)
```

Рядок `var query = source.Where(...)` нічого не виконує: лічильник у лямбді
після нього дорівнює 0. Запит виконується лише тоді, коли його перебирають, —
тут це кожен виклик `query.Count()` і `ToList()`. Перший `Count()` пройшов 20
замовлень і знайшов 7; після `source.Add` другий `Count()` виконав той самий
запит **заново** над 21 елементом (перевірок стало 41) і побачив нове
замовлення O-999 — тому 7 і 8. `ToList()` зафіксував 8 елементів в окремому
списку: після `source.Clear()` запит дає 0, а `snapshot.Count` — властивість,
що читає збережене число, — так і лишається 8. У `ReportService` кожен метод
закінчується `ToList` (або агрегатом), тому звіт виконується рівно один раз, у
момент виклику, і Cli отримує вже знімок.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `grep -nE "\.Where\|GroupBy" src/Cli/Program.cs` | порожньо: шляхи і підкоманда — через `FirstOrDefault` |
| Два запуски `report-top` | вивід однаковий |
| `report-expensive --empty`, `report-sum --empty` | `(порожньо)` і нулі, код виходу 0 |
| Типи результатів | `IReadOnlyList<OrderRow / CustomerTotal / GroupSummary / ProductSales / …>`, кортеж у `Totals` — жодного `Order` |
| `grep -rn AsParallel src` | порожньо |
| `grep -rn "Console\." src/Core` | порожньо |
| Попередні режими (`--events`, `--domain`, `--import`, `--file`) | працюють; `report-*` теж приймає `--file` |
| `dotnet build` (net8.0 і net10.0) | 0 Warning(s), 0 Error(s) |

### Додаткові завдання

**1. Join і GroupJoin.** `SampleData.Customers()` — довідник восьми клієнтів
(`CustomerDto` тижня 3); C-008 навмисно без замовлень.

```csharp
customers.GroupJoin(orders,
    customer => customer.Id,
    order => order.CustomerId,
    (customer, customerOrders) => new CustomerActivity(customer.Id, customer.Name,
        customerOrders.Count(), customerOrders.Where(IsConfirmed).Sum(order => order.Total)),
    StringComparer.OrdinalIgnoreCase)
```

```
> report-customers
Клієнти довідника та їхні замовлення (GroupJoin):
  C-006  Софія Ткаченко   замовлень:   3   виручка:   63127.78 грн
  C-001  Іван Петренко    замовлень:   3   виручка:   51759.80 грн
  ...
  C-005  Тарас Мельник    замовлень:   3   виручка:    3199.70 грн
  C-008  Ірина Савчук     замовлень:   0   виручка:       0.00 грн

> report-join
Замовлення дорожчі за 10000 грн з іменами клієнтів (Join):
  Софія Ткаченко   O-008  Confirmed    56397.98 грн
  Олена Коваль     O-019  Confirmed    32889.90 грн
  ...
```

`GroupJoin` віддає кожному клієнту групу його замовлень, і клієнт без
замовлень теж лишається (порожня група → 0, як `LEFT JOIN`). `Join` — внутрішнє
з'єднання: пара утворюється лише за збігу ключів, тож C-008 у `report-join`
потрапити не може. Сортування імен свідомо не використано: `Ordinal` ставить
`І` (U+0406) перед `А` (U+0410), а культурне порівняння залежало б від ОС.

**2. Метод-розширення `TopBy`.** `src/Core/Reports/EnumerableExtensions.cs`:

```csharp
public static IEnumerable<T> TopBy<T, TKey>(this IEnumerable<T> source,
    Func<T, TKey> keySelector, Func<T, string> tieBreaker, int n)
```

Використано в трьох звітах: `TopCustomers`, `TopOrders`, `TopProducts`. Другий
ключ зроблено обов'язковим параметром, тому забути `ThenBy` у новому топ-N
неможливо. Метод не містить `yield`, тому `ArgumentOutOfRangeException` на
від'ємне `n` виникає одразу під час виклику, а сам запит лишається відкладеним
до `ToList`.

**3. Синтаксис запитів.** `ReportService.ByStatusQuery`:

```csharp
from order in source
group order by order.Status.ToString() into g
let total = g.Sum(order => order.Total)
orderby total descending, g.Key
select new GroupSummary(g.Key, g.Count(), total)
```

`report-query` друкує обидва варіанти і `Результати збігаються: True` —
record порівнюються `SequenceEqual` за значенням. Порівняння читабельності:

| | Методи | Запити |
|---|---|---|
| Групування з підсумком | ключ і агрегати в одному `Select(g => …)` | `group … by … into g` читається як речення, `let` дає ім'я сумі, і `g.Sum` рахується один раз для сортування і для результату |
| Кілька ключів сортування | `OrderByDescending(...).ThenBy(...)` | `orderby total descending, g.Key` — коротше |
| Компаратор (`StringComparer.Ordinal`) | передається другим аргументом | **передати неможливо**: `orderby g.Key` бере стандартне порівняння рядків з урахуванням культури |
| `Take`, `First`, `ToList`, `TopBy` | частина ланцюжка | лише через дужки й виклик методу після запиту |

Для звіту з групуванням у центрі синтаксис запитів справді читається легше. Для
`TopCustomers`, `ExpensiveOrders` і всього з `Take`/`TopBy` ланцюжок методів
природніший, а неможливість задати компаратор — вагома причина лишити в
основному коді методи. Ключі станів — латиниця, тому тут результати збігаються.

**4. Stopwatch на 100 000 записів.** `SampleData.Generate(100_000)` створює
замовлення через ті самі `Order.Create` / `AddLine` / `Confirm` з фіксованим
зерном `Random`. `BenchmarkScenario` для кожного варіанта робить 5 прогрівних
запусків, перед кожним із 10 вимірів викликає `GC.Collect()` і друкує
найкращий час. Варіанти — у `src/Core/Reports/ReportVariants.cs`.

```bash
dotnet run --project src/Cli -c Release -f net10.0 -- report-bench
```

```
Згенеровано замовлень: 100000 за 102 мс
Звіт «дорожчі за 30000 грн», найкращий час з 10 запусків:
  Where → OrderBy → Select → ToList                20.44 мс   записів: 36563
  Where → ToList → OrderBy → Select → ToList       16.81 мс   записів: 36563
  OrderBy → Where → Select → ToList (помилка)      48.48 мс   записів: 36563
  результати однакові: True
Агрегати (кількість, сума, середнє, максимум):
  один ToList, потім 4 агрегати                     4.00 мс   записів: 69945
  4 агрегати по відкладеному запиту                12.18 мс   записів: 69945
  результати однакові: True
```

| Порівняння | Час, мс (3 запуски) | Висновок |
|---|---|---|
| без `ToList` у середині | 20.4 – 25.7 | еталон |
| з `ToList` після `Where` | 16.8 – 17.4 | на ~18 % **швидше** |
| `OrderBy` до `Where` | 48.2 – 50.2 | у ~2,4 раза повільніше |
| 4 агрегати по відкладеному запиту | 12.1 – 12.3 | у ~3 рази повільніше за один `ToList` |

- `OrderBy` до `Where` сортує всі 100 000 елементів замість 36 563 і рахує
  `Order.Total` для кожного — підтверджено, що фільтрувати треба спочатку.
- Відкладений запит у `TotalsDeferred` проходиться чотири рази (`Any` — лише до
  першого елемента), і кожного разу заново фільтрує й перераховує `Order.Total`
  з рядків. Один `ToList` у `Totals` — один прохід.
- Проміжний `ToList` після `Where` на цих даних не шкодить, а трохи пришвидшує.
  Ймовірна причина: `OrderBy` над `List<T>` знає кількість елементів, тому і його
  буфер, і підсумковий `ToList` після `Select` виділяються одразу потрібного
  розміру, а над ітератором `Where` довжина невідома і масиви ростуть подвоєнням.
  Ціна — ще один список на 36 563 посилання в пам'яті. Тобто «зайвий» `ToList`
  перед буферизувальним оператором (`OrderBy`, `GroupBy`) майже нічого не
  коштує, бо той однаково збирає всю послідовність.
- Перше вимірювання без прогріву давало протилежний результат: повільнішим
  виходив той варіант, що запускався першим, хоч би яким він був (перевірено
  перестановкою). Причина — багаторівнева JIT-компіляція і збирання сміття,
  тому прогрів і `GC.Collect()` перед виміром обов'язкові.

### Що зміниться на тижні 11 (IQueryable)

Над `IQueryable<Order>` з EF Core ті самі `Where`, `GroupBy`, `OrderBy`, `Select`
провайдер перекладе на SQL (`WHERE`, `GROUP BY`, `ORDER BY`), і лямбди стануть
деревами виразів, а не делегатами. Тому в них не можна буде викликати
довільні методи C#: `Order.Total` (сума з рядків у пам'яті), `IsConfirmed`,
`DateOnly.ToString("yyyy-MM")` і `StringComparer` у `GroupBy` SQL-провайдер
не перекладе — їх доведеться замінити на вирази над колонками (`Sum` по
`Lines`, `Year`/`Month`) або виконати після `ToList`/`AsEnumerable`. `ToList`
наприкінці лишиться точкою, де відбувається запит до бази.

## Асинхронний імпорт, скасування, доменні винятки, тести (лабораторна 8)

```bash
dotnet test                                                            # 28 тестів, лише Core
dotnet run --project src/Cli -f net10.0 -- import-orders               # data/orders-import.json → 17 записів
dotnet run --project src/Cli -f net10.0 -- import-orders --repeat      # + повторний імпорт: 0 (ідемпотентність)
dotnet run --project src/Cli -f net10.0 -- import-orders data/orders-broken.json   # «Дані відхилено: Запис 3: …»
dotnet run --project src/Cli -f net10.0 -- import-orders nope.json     # «Файл не знайдено: …»
dotnet run --project src/Cli -f net10.0 -- import-orders --stream      # потоковий імпорт (IAsyncEnumerable)
```

### Як перевірити скасування

```bash
# таймаут: 600 000 замовлень (~260 МБ, файл створюється один раз у тимчасовому каталозі ОС)
dotnet run --project src/Cli -f net10.0 -- import-orders --big=600000 --timeout=2000
# Ctrl+C: запустити і натиснути Ctrl+C, поки малюється смуга «Читання файлу»
dotnet run --project src/Cli -f net10.0 -- import-orders --big=600000
```

Обидва сценарії завершуються повідомленням, а не стеком виклику: таймаут —
«Імпорт скасовано: спрацював таймаут. Операція не завершилася за 2 с.», Ctrl+C —
«Імпорт скасовано.» (код виходу 2). Значення прапорців пишуться через `=`
(`--timeout=2000`), щоб число не стало позиційним аргументом — шляхом до файлу.

### Що стало асинхронним, а що — ні

| Операція | Як | Чому |
|---|---|---|
| Читання файлу імпорту | `FileStream(..., useAsync: true)` + `JsonSerializer.DeserializeAsync` / `DeserializeAsyncEnumerable` | справжнє введення-виведення: потік не блокується, поки диск віддає дані |
| `OrderService.ImportAsync` / `ImportStreamAsync` | `async Task<int>`, токен іде в `LoadAsync` і перевіряється в циклі | «асинхронність на всіх рівнях»: метод викликає асинхронний імпортер |
| `Program.cs` → `RunImportAsync` | top-level `await`, `Console.CancelKeyPress` | точка входу теж асинхронна — без `.Result` / `.Wait()` |
| `IOrderStore`, `InMemoryOrderStore` | синхронно | словник у пам'яті не чекає на диск; асинхронний контракт сховища з'явиться з EF Core (`ToListAsync`, `SaveChangesAsync`) на тижні 11 |
| `FileOrderStore`, CSV-імпортери тижня 3 | синхронно | зміна контракту `IOrderStore` зачепила б усі сценарії лаб 5–7; `Task.Run` навколо `File.ReadAllText` асинхронності не дав би |
| `ReportService` | синхронно | чисті обчислення над списком у пам'яті — чекати нема на що |

Фрагмент `JsonOrderImporter.LoadAsync`:

```csharp
ct.ThrowIfCancellationRequested();                       // скасований токен — файл навіть не відкривається
await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
dtos = await JsonSerializer.DeserializeAsync<List<OrderDto?>>(Track(stream), Options, ct)
       ?? throw new DomainException($"Файл {sourceName} не містить списку замовлень.");
for (int i = 0; i < dtos.Count; i++)
{
    ct.ThrowIfCancellationRequested();
    result.Add(ToOrder(dtos[i], i + 1));                 // ArgumentException → DomainException("Запис N: …", inner)
}
```

Ланцюжок токена: `Program.cs` (`CancellationTokenSource` + Ctrl+C) →
`ImportCommand` → `OrderService.WithTimeoutAsync` (зв'язаний токен) →
`OrderService.ImportAsync` → `JsonOrderImporter.LoadAsync` → `DeserializeAsync`.
Перевірка `ThrowIfCancellationRequested` на початку `LoadAsync` важлива: без неї
тест із заздалегідь скасованим токеном і неіснуючим `any.json` отримав би
`FileNotFoundException`, а не скасування.

Обробка в Cli — порядок `catch` має значення:

```csharp
catch (OperationCanceledException) { Console.WriteLine("Імпорт скасовано."); return 2; }
catch (TimeoutException ex)        { Console.WriteLine($"Імпорт скасовано: спрацював таймаут. {ex.Message}"); return 2; }
catch (DomainException ex)         { Console.WriteLine($"Дані відхилено: {ex.Message}"); return 1; }
catch (FileNotFoundException ex)   { Console.WriteLine($"Файл не знайдено: {ex.FileName}"); return 1; }
catch (IOException ex)             { Console.WriteLine($"Помилка введення-виведення: {ex.Message}"); return 1; }
```

### DomainException чи ArgumentException

`Core/DomainException.cs` — порушення **бізнес-правила**: дія недопустима в
поточному стані предметної області, хоча аргументи самі по собі коректні.
`ArgumentException` (`ArgumentOutOfRangeException`) — некоректний **аргумент**
методу, помилка того, хто викликає.

| Ситуація | Виняток |
|---|---|
| `AddLine` у підтверджене замовлення | `DomainException`: «Замовлення O-001 вже підтверджено: додавати рядки можна лише в чернетці» |
| Повторне `Confirm` | `DomainException`: «Замовлення O-001 вже підтверджено» |
| `Confirm` порожнього, перехід «скасоване → підтверджене» | `DomainException` |
| `Confirm("O-404")`, `AddLine("O-404", …)` у сервісі | `DomainException`: «Немає замовлення з id=O-404.» |
| Запис файлу імпорту з порушеним інваріантом, файл — не JSON-масив | `DomainException("Запис 3: …", inner)` — початковий виняток в `InnerException` |
| `AddLine(…, quantity: 0)`, від'ємна ціна, порожній `customerId` | `ArgumentOutOfRangeException` / `ArgumentException` |
| Дубль id у сховищі | `InvalidOperationException` — контракт сховища, а не правило домену |
| Немає файлу, помилка диска | `FileNotFoundException` / `IOException` — технічні, не маскуються |
| Ctrl+C, таймаут | `OperationCanceledException` проходить наскрізь; таймаут → `TimeoutException` |

Під час імпорту `ArgumentException` із `Order.FromDto` стає `DomainException`
з номером запису: для `FromDto` це некоректний аргумент, але для імпорту — це
відхилені дані користувача. `JsonException` загортається так само, і
`InnerException` зберігає номер рядка і позицію помилки в JSON.

### Тести

`tests/Core.Tests` (xUnit, net10.0) посилається лише на `src/Core`. Сховище —
`InMemoryOrderStore`, час — `FakeTimeProvider`, імпорт — `FakeOrderImporter` або
`MemoryStream`; набір `TestData.Orders()` оголошено в проєкті тестів. Диск
використовує один тест — тимчасовий файл видаляється у `finally`.

| Тест | Що перевіряє | Очікуваний результат |
|---|---|---|
| `AddLine_ToConfirmedOrder_ThrowsDomainException_AndKeepsTotal` | інваріант варіанта «вже підтверджено» | `DomainException`, сума лишилася 10 000 |
| `AddLine_WithZeroQuantity_ThrowsArgumentOutOfRange_AndKeepsLines` | аргумент, а не бізнес-правило | `ArgumentOutOfRangeException`, рядків 0 |
| `Confirm_EmptyOrder_ThrowsDomainException` | порожнє замовлення не підтверджується | `DomainException` |
| `Confirm_MissingOrder_ThrowsDomainException` | операція над неіснуючим id | `DomainException` |
| `CreateOrder_RaisesChangedExactlyOnce` | подія тижня 6 | рівно одна подія `Created` з id замовлення |
| `FailedOperation_RaisesNoEvent` | відмова без події | 0 подій |
| `Total_AfterAddingLines_IsSumOfLineTotals` ×3 | сума після додавання рядків (варіант) | 10 000 / 15 000 / 27 500 |
| `ExpensiveOrders_CountsOnlyAboveThreshold` ×4 | звіт на кількох порогах | 4 / 3 / 1 / 0 |
| `TopOrders_IsDeterministic` | топ-N з однаковими сумами | `O-BIG`, `O-MID` (а не `O-TIE`) |
| `Totals_CountOnlyConfirmedOrders`, `Totals_OnEmptySource_ReturnsZeros` | агрегати | `(3, 20000, 6666.67, 10000)`, нулі |
| `ImportAsync_WhenAlreadyCancelled_Throws` | скасування до початку | `OperationCanceledException`, диск не зачеплено |
| `ImportAsync_FileWithInvalidRecord_ThrowsDomainException_WithRecordNumber` | тимчасовий файл із записом quantity = 0 | «Запис 2: …», `InnerException` — `ArgumentOutOfRangeException`, сховище порожнє |
| `LoadAsync_MalformedJson_WrapsJsonException` | обірваний JSON | `DomainException` з `JsonException` усередині |
| `LoadAsync_ValidJson_ReturnsOrdersThroughInvariants` | розбір трьох записів | id, сума 201, стан `Cancelled` |
| `ImportAsync_RaisesEventPerOrder_AndSecondRunAddsNothing` | подія на кожен запис, ідемпотентність | 5 і 0, п'ять подій `Imported` |
| `ImportAsync_CancelledMidway_StopsAfterCurrentRecord` | токен перевіряється в циклі | скасування, у сховищі 1 запис |
| `StreamAsync_*`, `ImportStreamAsync_AddsEveryStreamedOrder` | додаткове 1 | порядок файлу; `WithCancellation` зупиняє після першого |
| `WithTimeoutAsync_WhenTimeoutElapses_ThrowsTimeoutException` | додаткове 2 | `TimeoutException`, усередині — `OperationCanceledException` |
| `WithTimeoutAsync_WhenUserCancels_ThrowsOperationCanceled_NotTimeout` | додаткове 2, контроль | `OperationCanceledException`, не таймаут |
| `LoadAsync_ReportsGrowingProgress_EndingAt100` | додаткове 3 | відсотки зростають, останній — 100 |

```
Passed!  - Failed:     0, Passed:    28, Skipped:     0, Total:    28
```

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `grep -rnE "\.Result\b\|\.Wait\(\)\|async void\|Task\.Run" src tests --include='*.cs'` | лише коментар «без Task.Run» у `JsonOrderImporter` |
| `dotnet test` двічі поспіль | 28 / 28 обидва рази |
| Тести і `data/` | жоден тест не читає `data/`; тимчасовий файл — у `finally` |
| `ProjectReference` у `Core.Tests.csproj` | лише `src/Core/Core.csproj` |
| `dotnet build` | 0 Warning(s), 0 Error(s) |
| Попередні режими (`--domain`, `--events`, `report-*`, без аргументів) | працюють; у сценаріях відмов тепер видно `DomainException` |

### Додаткові завдання

**1. Потоковий імпорт.** `IOrderStreamImporter.StreamAsync` повертає
`IAsyncEnumerable<Order>`: `JsonOrderImporter` читає масив через
`JsonSerializer.DeserializeAsyncEnumerable` і віддає замовлення по одному, а
`OrderService.ImportStreamAsync` додає їх через `await foreach` без проміжного
списку. Параметр токена позначено `[EnumeratorCancellation]`, тому токен, переданий
через `.WithCancellation(ct)`, теж доходить до ітератора — це доводить тест
`StreamAsync_TokenFromWithCancellation_StopsEnumeration`. `yield return` не можна
ставити в `try` з `catch`, тому в `try` лише `MoveNextAsync` — для загортання `JsonException`.

**2. Зв'язані токени.** `OrderService.WithTimeoutAsync(operation, timeout, ct)`
створює `CancellationTokenSource(timeout, TimeProvider)` і
`CreateLinkedTokenSource(ct, timeoutCts.Token)`. Якщо скасовано зв'язаний токен, а
токен користувача — ні, спрацював саме таймаут, і сервіс кидає `TimeoutException`
з `OperationCanceledException` усередині. Таймер бере час із `TimeProvider` сервісу,
тож тест просуває `FakeTimeProvider.Advance(2 с)` і не чекає реальних двох секунд.

**3. IProgress&lt;int&gt;.** `JsonOrderImporter(progress)` обгортає потік у
`ProgressReadStream`, що після кожного читання повідомляє відсоток прочитаних байтів
(лише коли відсоток змінився). Підписник у Cli — `ConsoleProgress` — малює смугу
`[##########----------]  33 %` (у файл чи конвеєр — рядок на кожні 25 %).
`Progress<T>` не використано: у консолі немає `SynchronizationContext`, і його
обробники пішли б у пул потоків — смуга могла б домалюватися після підсумку.

**4. Покриття.**

```bash
dotnet test --collect:"XPlat Code Coverage"     # tests/Core.Tests/TestResults/<guid>/coverage.cobertura.xml
```

| Частина Core | Рядків покрито |
|---|---|
| `Services/OrderService.cs` | 85 % |
| `Storage/JsonOrderImporter.cs` | 82 % |
| `Domain/OrderLine.cs`, `Domain/Order.cs` | 79 %, 77 % |
| `Storage/InMemoryOrderStore.cs` | 79 % |
| Увесь Core | 36 % (330 з 905) |

Не покрито: CSV/JSON-імпортери товарів тижня 3, `FileOrderStore` і
`CachingOrderStore`, `SampleData`, `EnvironmentInfo`, `ReportVariants` для
Stopwatch і частина звітів тижня 7 (GroupJoin, за місяцями). Це прийнятно: тести
лабораторної покривають ключову логіку — інваріанти, сервіс, події, імпорт і
скасування; `FileOrderStore` працює з диском і є кандидатом на інтеграційні
тести, а демо-дані й інформація про середовище не містять бізнес-правил.

### Що зміниться на тижнях 10–11

Minimal API прийме `CancellationToken` параметром обробника — той самий токен
`HttpContext.RequestAborted` піде в `ImportAsync`. На тижні 11 `IOrderStore`
отримає асинхронні методи поверх `ToListAsync` / `SaveChangesAsync`, а `ImportAsync`
зможе зберегти всі записи однією транзакцією: зараз скасування посеред імпорту
лишає вже додані замовлення (повторний запуск їх пропустить — імпорт ідемпотентний).

## Шляхи, JSON, конфігурація, secrets (лабораторна 9)

```bash
dotnet run --project src/Cli -- config                    # звідки взялися налаштування
dotnet run --project src/Cli -- import                    # колекція з файлу даних; файлу немає → 0 записів
dotnet run --project src/Cli -- import --sample           # демо: samples/orders-import.json → сховище (17)
dotnet run --project src/Cli -- import data/orders-import.json      # довільний файл (шлях від cwd)
dotnet run --project src/Cli -- import data/orders-broken.json      # «Дані відхилено: …, запис 3: …»
dotnet run --project src/Cli -- export                    # уся колекція → файл даних (порожня → [])
dotnet run --project src/Cli -- export out/orders.json    # + копія у довільний файл
dotnet test                                               # 40 тестів
```

Cli має одну цільову платформу `net10.0`, тому `-f` не потрібен і `dotnet run` працює з будь-якого
каталогу: з кореня solution, з `src/Cli` (`dotnet run -- export`) чи з `/tmp`
(`dotnet run --project <шлях>/src/Cli -- export`). Мультитаргетинг `net8.0;net10.0` лишився в Core.
Видалений `data/` або `orders.json` — не помилка: `import` показує порожню колекцію, `export` пише `[]`.

Очікуваний вивід (профіль Development):

```
[debug] Середовище: Development (CROSSAPP_ENVIRONMENT)
[debug] Поточний каталог : …/CrossApp
[debug] Каталог застосунку: …/CrossApp/src/Cli/bin/Debug/net10.0/
Файл даних : …/CrossApp/src/Cli/bin/Debug/net10.0/data/orders.json
ApiKey: присутній, довжина 13
Експортовано 20 записів.
```

### Профілі

Профіль обирає змінна `CROSSAPP_ENVIRONMENT` (без неї — `Development`). Спершу читається
`appsettings.json`, потім `appsettings.{профіль}.json` перекриває його ключі.

| | Development | Production |
|---|---|---|
| `Logging:MinimumLevel` | `Debug` — видно рядки `[debug]` | `Warning` — лише попередження |
| `Storage:Location` | `App` → `AppContext.BaseDirectory` | `LocalAppData` → `SpecialFolder.LocalApplicationData` |
| `Storage:DataPath` | `data` | `CrossApp` |
| Файл даних (macOS) | `src/Cli/bin/Debug/net10.0/data/orders.json` | `~/Library/Application Support/CrossApp/orders.json` |
| user-secrets | підключаються | ні — секрет лише зі змінної середовища |

### Ключі конфігурації

| Ключ | Типово | Змінна середовища | Опис |
|---|---|---|---|
| `EnvironmentName` | `Production` / профіль | `CROSSAPP_EnvironmentName` | назва профілю у виводі `config` |
| `Logging:MinimumLevel` | `Information` | `CROSSAPP_Logging__MinimumLevel` | `Trace`, `Debug`, `Information`, `Warning`, `Error` |
| `Storage:Location` | `App` | `CROSSAPP_Storage__Location` | від чого рахується відносний `DataPath` |
| `Storage:DataPath` | `data` | `CROSSAPP_Storage__DataPath` або `CROSSAPP_DATA_PATH` | каталог даних; абсолютний шлях — як є |
| `Storage:FileName` | `orders.json` | `CROSSAPP_Storage__FileName` | ім'я файлу сховища |
| `Orders:Currency` | `UAH` | `CROSSAPP_Orders__Currency` | валюта у виводі сум (ключ варіанта «Замовлення») |
| `Integration:ApiKey` | — | `CROSSAPP_Integration__ApiKey` | секрет: лише user-secrets або змінна, **ніколи** не appsettings.json |

Порядок джерел (пізніше перекриває раніше): `appsettings.json` → `appsettings.{Env}.json` →
user-secrets (лише Development) → змінні `CROSSAPP_*` → аргументи `--Розділ:Ключ=значення` →
проста змінна `CROSSAPP_DATA_PATH` (тільки для шляху). Двокрапка у змінних середовища
замінюється подвійним підкресленням: `Storage:DataPath` → `CROSSAPP_Storage__DataPath`.

### Приклади змінних

bash / zsh (змінна діє лише на одну команду):

```bash
CROSSAPP_DATA_PATH=/tmp/crossapp-data dotnet run --project src/Cli -f net10.0 -- export
CROSSAPP_ENVIRONMENT=Production dotnet run --project src/Cli -f net10.0 -- config
CROSSAPP_Storage__FileName=orders-test.json dotnet run --project src/Cli -f net10.0 -- export
CROSSAPP_Integration__ApiKey=from-env dotnet run --project src/Cli -f net10.0 -- config
dotnet run --project src/Cli -f net10.0 -- config --Storage:DataPath=tmp --Orders:Currency=EUR
```

PowerShell (змінна діє до кінця сесії терміналу; прибрати — `Remove-Item Env:CROSSAPP_DATA_PATH`):

```powershell
$env:CROSSAPP_DATA_PATH = "$env:TEMP\crossapp-data"
$env:CROSSAPP_ENVIRONMENT = "Production"
$env:CROSSAPP_Integration__ApiKey = "from-env"
dotnet run --project src/Cli -f net10.0 -- export
```

### Secret `Integration:ApiKey`

```bash
dotnet user-secrets init --project src/Cli                                  # один раз: UserSecretsId у Cli.csproj
dotnet user-secrets set "Integration:ApiKey" "<значення-ключа>" --project src/Cli
dotnet user-secrets list --project src/Cli
```

У репозиторії лише `<UserSecretsId>` у `Cli.csproj`; саме значення лежить поза ним:
`~/.microsoft/usersecrets/<UserSecretsId>/secrets.json` (Linux, macOS) або
`%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` (Windows). Шлях до цього
файлу друкує `config`. Застосунок читає `config["Integration:ApiKey"]` і показує лише
«присутній, довжина N». Перевірка: `git status` після `set` — чистий, `git grep "<значення-ключа>"` — порожньо.

### Шляхи

- Файл даних: `StorageOptions.ResolveFullPath(baseDir)` — `Path.Combine` + `Path.GetFullPath`,
  каталог створюється, якщо його видалили. Базовий каталог — `AppContext.BaseDirectory`
  (або `LocalApplicationData`), тому `dotnet run` з кореня solution, з `src/Cli` чи
  `dotnet …/Cli.dll` з будь-якого каталогу дає той самий файл.
- `appsettings*.json` копіюються в `bin/` і `publish/` (`CopyToOutputDirectory` у `Cli.csproj`).
- Вхідні приклади з `data/` копіюються в `bin/…/samples/`: типові файли лаб 3–8 більше не
  шукаються відносно поточного каталогу. Шлях, переданий аргументом, — відносно поточного
  каталогу, як у будь-якої консольної утиліти.
- Пошук `C:\`, `/home/`, `"\\"` у `src` — порожній.

### JSON і атомарний запис

`OrderJsonFile` — один набір `JsonSerializerOptions` для сховища, експорту й імпорту:
camelCase-імена (`PropertyNamingPolicy`), регістронезалежне читання (відкриваються й файли
попередніх лабораторних з `"Id"`), `UnsafeRelaxedJsonEscaping` — кирилиця у файлі як є,
а не `\u041D…`. Запис: повний вміст у `orders.json.tmp`, потім `File.Move(tmp, path,
overwrite: true)` — збій посеред запису псує лише `.tmp`, основний файл лишається цілим.
Зіпсований JSON чи запис, що порушує інваріанти, дає «Дані відхилено: Файл …, запис N: …»
і код виходу 1 замість стека виклику.

## Minimal API: CRUD над Core, валідація, OpenAPI (лабораторна 10)

```bash
dotnet run --project src/Api                                   # профіль http: http://localhost:5080, Development
dotnet run --project src/Api --urls http://localhost:5080      # те саме явно (без launchSettings — Production)
open http://localhost:5080/scalar/v1                           # Scalar UI;  документ: /openapi/v1.json
dotnet test                                                    # Core.Tests 48 + Api.Tests 18 (на тижні 10)
```

Порт **5080** зафіксовано у `src/Api/Properties/launchSettings.json` (профіль `http`). Якщо порт
зайнятий («Address already in use»): `lsof -ti tcp:5080 | xargs kill`. На тижні 10 сховище було в
пам'яті (`Storage:Provider` / `Storage:Seed`); з тижня 11 це SQLite — див. розділ «EF Core + SQLite».

### Маршрути

| Метод | Шлях | Тіло | Коди відповідей |
|---|---|---|---|
| GET | `/api/v1/orders?page=1&pageSize=20&search=…` | — | 200 `{items,total,page,pageSize}`; 400 (page < 1, pageSize ∉ 1..100) |
| GET | `/api/v1/orders/{id}` | — | 200 `OrderResponse`; 404 |
| GET | `/api/v1/orders/{id}/total` | — | 200 `{id,linesCount,total,currency}`; 404 |
| POST | `/api/v1/orders` | `SaveOrderRequest` | 201 + `Location: /api/v1/orders/{id}`; 400; 415 (без `Content-Type: application/json`) |
| PUT | `/api/v1/orders/{id}` | `SaveOrderRequest` | 200 `OrderResponse`; 400; 404; 409 (не чернетка) |
| DELETE | `/api/v1/orders/{id}` | — | 204; 404 |
| POST | `/api/v1/orders/{id}/confirm` | — | 200; 404; 409 (вже підтверджене, порожнє, скасоване) |
| POST | `/api/v1/orders/{id}/cancel` | — | 200; 404; 409 (вже скасоване) |
| GET | `/health` | — | 200 `{"status":"ok"}` (не в OpenAPI) |

Будь-який необроблений виняток — 500 `ProblemDetails` без типу винятку, стека і шляхів; деталі — лише в журналі сервера.

### Контракт JSON

```json
// SaveOrderRequest (POST, PUT): createdAt необов'язковий
{ "customer": "C-001", "createdAt": "2026-11-16T10:00:00",
  "lines": [ { "productId": "P-001", "productName": "Ноутбук", "unitPrice": 24999, "quantity": 1 } ] }

// OrderResponse
{ "id": "O-A330E660", "customer": "C-001", "createdAt": "2026-11-16T20:22:20.89", "status": "Draft",
  "lines": [ { "productId": "P-001", "productName": "Ноутбук", "unitPrice": 24999, "quantity": 1, "lineTotal": 24999 } ],
  "total": 24999 }
```

Правила `SaveOrderRequest`: `customer` — обов'язковий, до 50 символів, літери/цифри/дефіс;
`lines` — від 1 до 100 рядків (**порожнім бути не може** — правило варіанта); у рядку `productId` —
до 20 символів, `productName` — до 200, `unitPrice` > 0, `quantity` від 1 до 10 000; `createdAt` — не в
майбутньому. Порушення → 400 з ключами `Customer`, `Lines`, `Lines[0].Quantity` тощо.

### curl

```bash
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customer":"C-001","lines":[{"productId":"P-001","productName":"Ноутбук Lenovo IdeaPad 15","unitPrice":24999,"quantity":1}]}'
# HTTP/1.1 201 Created
# Location: /api/v1/orders/O-A330E660
# {"id":"O-A330E660","customer":"C-001",…,"status":"Draft",…,"total":24999}

curl -i http://localhost:5080/api/v1/orders/O-A330E660                 # 200
curl -i http://localhost:5080/api/v1/orders/O-A330E660/total           # {"id":…,"linesCount":1,"total":24999,"currency":"UAH"}
curl -i -X PUT http://localhost:5080/api/v1/orders/O-A330E660 -H "Content-Type: application/json" \
  -d '{"customer":"C-001","lines":[{"productId":"P-001","productName":"Ноутбук","unitPrice":24999,"quantity":2}]}'   # 200
curl -i -X PUT http://localhost:5080/api/v1/orders/O-A330E660 -H "Content-Type: application/json" \
  -d '{"customer":"","lines":[{"productId":"P-001","productName":"","unitPrice":0,"quantity":-1}]}'                   # 400
curl -i -X POST http://localhost:5080/api/v1/orders/O-A330E660/confirm  # 200, повторно — 409
curl -i -X DELETE http://localhost:5080/api/v1/orders/O-A330E660        # 204
curl -i http://localhost:5080/api/v1/orders/O-A330E660                 # 404
curl -s -G http://localhost:5080/api/v1/orders --data-urlencode "search=ноутбук" --data-urlencode "pageSize=2"
```

Відповідь 400 (порожні клієнт і назва):

```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "Customer": ["Клієнт обов'язковий."],
              "Lines[0].ProductName": ["Назва товару обов'язкова."],
              "Lines[0].UnitPrice": ["Ціна має бути додатною."],
              "Lines[0].Quantity": ["Кількість має бути більшою за нуль."] },
  "traceId": "00-…" }
```

`"quantity":"abc"` і порожнє тіло — теж 400 (`BadRequestExceptionHandler`), ключ помилки — шлях
у JSON: `"errors": { "$.lines[0].quantity": ["Значення має неправильний тип або формат."] }`.
409: `{"title":"Конфлікт із поточним станом замовлення.","status":409,"detail":"Замовлення O-… вже підтверджено"}`.

### Чому DTO окремо від сутності

`Order` має приватні сетери, обчислювану `Total`, інваріанти і методи переходу станів — це модель
поведінки, а не формат обміну. `OrderResponse` / `SaveOrderRequest` фіксують для curl, Scalar і
Blazor стабільні назви полів (`customer`, `createdAt`, `lines`), тож перейменування властивості
сутності чи заміна сховища на EF Core не змінять JSON. Вхідний DTO не містить `id`, `status` і `total` —
клієнт фізично не може їх нав'язати (захист від over-posting).

### Життєві цикли в DI

| Сервіс | Час життя | Чому |
|---|---|---|
| `IAsyncOrderStore` → `SynchronizedOrderStore` (до тижня 11; клас видалено на тижні 13) | Singleton | дані в пам'яті мають жити між запитами; один екземпляр на всі потоки — тому `SemaphoreSlim` і копії замовлень |
| `IValidator<SaveOrderRequest>`, `IValidator<ListOrdersQuery>` | Singleton | валідатори без стану, правила будуються один раз |
| `TimeProvider` | Singleton (`TimeProvider.System`) | системний годинник; у тестах підміняється |
| `IOptions<OrdersOptions>` | Singleton | налаштування `Orders:Currency` |
| `ValidationFilter<T>` | створюється на кінцеву точку | отримує валідатор із DI через конструктор |

Scoped з'явиться на тижні 11: `DbContext` не потокобезпечний і має жити рівно один HTTP-запит, тож
`EfOrderStore` буде Scoped. Singleton не може залежати від Scoped (captive dependency).

### Додаткові завдання

1. **Пагінація.** `GET /api/v1/orders?page=&pageSize=&search=` → `{ items, total, page, pageSize }`.
   Запит — `OrderPageQuery.Apply(IQueryable<Order>)` у Core: фільтр, стабільне сортування (новіші
   спершу, далі за id), `Skip/Take`. Межі перевіряє `ListOrdersQueryValidator`.
2. **FluentValidation + AddEndpointFilter.** `ValidationFilter<T>` знаходить аргумент типу `T`,
   викликає `IValidator<T>` з DI і повертає `TypedResults.ValidationProblem` до виклику обробника.
3. **DomainException → 409.** `DomainExceptionHandler : IExceptionHandler`; домен кидає виняток
   (`Order.Revise` для не-чернетки, повторний `Confirm`), Api лише перекладає його в HTTP.
4. **Інтеграційні тести.** `tests/Api.Tests` на `WebApplicationFactory<Program>`: POST → 201,
   GET за `Location` → 200; повний CRUD → 404; 400 / 409 / 415 / 500 без деталей; OpenAPI/Scalar
   200 у Development і 404 у Production.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| Scalar `/scalar/v1`, документ `/openapi/v1.json` | 8 операцій `/api/v1/orders…`, коди 200/201/204/400/404/409 |
| Цикл create → read → update → delete → read | 201 → 200 → 200 → 204 → 404 |
| Порожнє тіло, `"quantity":"abc"`, `page=abc` | 400, не 500 |
| Слово `Exception`, шляхи з диска у відповідях | відсутні (тест `UnexpectedError_Returns500_WithoutDetails`) |
| `grep -rn AspNetCore src/Core` | порожньо — Core без ASP.NET |
| Production: `/openapi/v1.json`, `/scalar/v1` | 404 |
| `dotnet build` / `dotnet test` | 0 Warning(s) / 48 + 18 passed |

### Що змінилося на тижні 11 (EF Core)

`IAsyncOrderStore` отримав реалізацію `EfOrderStore`, реєстрація — `AddDbContext` +
`AddScoped<IAsyncOrderStore, EfOrderStore>` прямо в `Program.cs` (`OrderStorage.cs` видалено).
Маршрути, DTO, валідація і коди відповідей не змінилися. Деталі — у наступному розділі.

## EF Core + SQLite: міграції, зв'язок 1:N (лабораторна 11)

Api зберігає замовлення у файлі SQLite `src/Api/data/app.db`: дані живуть між запусками, окремий
сервер БД не потрібен, однаково працює на Windows / Linux / macOS. Рушій — пакет
`Microsoft.EntityFrameworkCore.Sqlite`. Схема створюється **лише міграціями** з
`src/Infrastructure/Migrations` (вони в git); сам файл `.db` у git не потрапляє.

### Інструменти (один раз на машину)

```bash
dotnet tool install --global dotnet-ef --version "10.*"     # або: dotnet tool update --global dotnet-ef --version "10.*"
dotnet ef --version                                          # 10.x; якщо command not found — додати ~/.dotnet/tools у PATH
sqlite3 --version                                            # macOS — уже є; Linux: sudo apt install sqlite3; Windows: winget install SQLite.SQLite
```

### Команди міграцій (з кореня репозиторію)

```bash
dotnet ef migrations add InitialCreate --project src/Infrastructure --startup-project src/Api   # уже зроблено, у git
dotnet ef database update            --project src/Infrastructure --startup-project src/Api   # створити/оновити БД
dotnet ef migrations list            --project src/Infrastructure --startup-project src/Api   # які міграції є і які застосовано
dotnet ef migrations script          --project src/Infrastructure --startup-project src/Api   # SQL для Production
dotnet ef migrations remove          --project src/Infrastructure --startup-project src/Api   # прибрати останню незастосовану
dotnet ef database drop              --project src/Infrastructure --startup-project src/Api   # видалити БД (запитає підтвердження)
sqlite3 src/Api/data/app.db ".tables"            # OrderLines  Orders  __EFMigrationsHistory  __EFMigrationsLock
sqlite3 -header -column src/Api/data/app.db "select * from Orders; select * from OrderLines;"
```

`--project` — де лежать `AppDbContext` і міграції (Infrastructure); `--startup-project` — звідки взяти
конфігурацію і DI (Api). Пакет `Microsoft.EntityFrameworkCore.Design` доданий **в обидва** проєкти:
у нього `PrivateAssets=all`, транзитивно в Api він не приходить. Наступна зміна схеми — нова
міграція: `dotnet ef migrations add <Назва> …`, потім `database update`.

У Development Api сам застосовує міграції під час старту (`Database.Migrate()` у `Program.cs`), тож
`dotnet run --project src/Api` на чистій копії репозиторію створить `src/Api/data/app.db`. У Production —
лише явним кроком (`database update`, `migrations script` або bundle).

### Рядок підключення: `ConnectionStrings:AppDb`

```json
"ConnectionStrings": { "AppDb": "Data Source=data/app.db" }
```

Відносний шлях рахується від `ContentRootPath` (каталог `src/Api`), а не від поточного каталогу
термінала, каталог `data/` створюється автоматично (`SqliteConnectionStrings.Resolve`). Тому
`dotnet run` і `dotnet ef` з будь-якого місця працюють з одним і тим самим файлом — його повний шлях
Api пише в журнал при старті: `База даних SQLite: …/src/Api/data/app.db`. Перевизначити:

```bash
ConnectionStrings__AppDb="Data Source=/tmp/orders.db" dotnet run --project src/Api      # змінна середовища
dotnet run --project src/Api -- --ConnectionStrings:AppDb="Data Source=data/demo.db"     # аргумент
```

### Як скинути БД

```bash
rm -f src/Api/data/app.db src/Api/data/app.db-shm src/Api/data/app.db-wal
dotnet ef database update --project src/Infrastructure --startup-project src/Api       # схема відтворюється з міграцій
# або те саме однією командою: dotnet ef database drop -f … && dotnet ef database update …
```

### Схема

| Таблиця | Стовпець | Тип SQLite | Обмеження |
|---|---|---|---|
| `Orders` | `Id` | TEXT(32) | **PK** |
| | `CustomerId` | TEXT(50) | NOT NULL |
| | `CreatedOn` | TEXT (DateTime) | NOT NULL |
| | `Status` | TEXT(16) | NOT NULL; enum → рядок `Draft` / `Confirmed` / `Cancelled` |
| `OrderLines` | `Id` | INTEGER | **PK** AUTOINCREMENT |
| | `OrderId` | TEXT(32) | NOT NULL, **FK → Orders.Id ON DELETE CASCADE** |
| | `LineNo` | INTEGER | NOT NULL; **UNIQUE (OrderId, LineNo)** — порядок рядків |
| | `ProductId` | TEXT(32) | NOT NULL |
| | `ProductName` | TEXT(200) | NOT NULL |
| | `UnitPrice` | TEXT (decimal 18,2) | NOT NULL |
| | `Quantity` | INTEGER | NOT NULL, `CHECK (Quantity > 0)` |

Сума замовлення в БД не зберігається — її рахує домен з рядків (`Order.Total`). SQLite не має типу
`decimal` і не перевіряє довжину `TEXT`: `HasMaxLength` / `HasPrecision` документують модель і
знадобляться іншому провайдеру; справжні перевірки даних — в домені і FluentValidation.

Фрагмент `Migrations/…_InitialCreate.cs` — дочірня таблиця:

```csharp
migrationBuilder.CreateTable(
    name: "OrderLines",
    columns: table => new
    {
        Id = table.Column<int>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
        OrderId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
        LineNo = table.Column<int>(type: "INTEGER", nullable: false),
        ProductId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
        ProductName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
        UnitPrice = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
        Quantity = table.Column<int>(type: "INTEGER", nullable: false)
    },
    constraints: table =>
    {
        table.PrimaryKey("PK_OrderLines", x => x.Id);
        table.CheckConstraint("CK_OrderLines_Quantity", "\"Quantity\" > 0");
        table.ForeignKey(name: "FK_OrderLines_Orders_OrderId", column: x => x.OrderId,
            principalTable: "Orders", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
    });
```

### Persistence-моделі і мапінг

`OrderRow` / `OrderLineRow` — моделі зберігання з публічними сетерами і навігаціями (`Lines`, `Order`);
доменні `Order` / `OrderLine` не змінено і навігацій до них не додано. `EfOrderStore` перетворює:

- **Row → Order** — лише через `Order.Create(...)`, `AddLine(...)` для кожного рядка за `LineNo`,
  потім `Confirm()` / `Cancel()` за статусом. Зіпсований рядок у БД дасть виняток, а не невалідний об'єкт.
- **Order → Row** — прості присвоєння полів; `LineNo` = позиція рядка в замовленні.

Читання — `AsNoTracking()` (`QueryAsync`, `GetByIdAsync`): контекст нічого не відстежує, бо змін не буде.
Запис — через відстежувані рядки і `SaveChangesAsync`: `UpdateAsync` оновлює наявні рядки на місці,
додає нові і видаляє зайві; `RemoveAsync` видаляє лише `Orders`, рядки прибирає `ON DELETE CASCADE`.
Пошук і пагінація виконуються в SQL (`WHERE … LIMIT … OFFSET`), у пам'ять приходить одна сторінка.
Вбудована в SQLite `upper()` знає лише латиницю, тому `SqliteUnicodeFunctions` підміняє її .NET-версією
при відкритті з'єднання — `search=мИшКа` знаходить «Мишка», як і на тижні 10.

Дубль первинного ключа (`SQLITE_CONSTRAINT`, 19) → з тижня 13 `DuplicateOrderException` (Core) за контрактом
`IAsyncOrderStore`, який кидає сам `EfOrderStore` → `DomainExceptionHandler` → **409**, а не 500 з текстом
«UNIQUE constraint failed». (Тижні 11–12: `InvalidOperationException` і окремий `UniqueConstraintExceptionHandler`
в Api, що розбирав `SqliteException`, — прибрано, бо Api не має знати про SQL.)
Номер замовлення в POST призначає сервер, тож повторний однаковий POST створює **друге** замовлення
(POST не ідемпотентний), а не конфлікт.

### Чому міграції, а не `EnsureCreated`

`EnsureCreated` створює схему за поточною моделлю лише тоді, коли БД ще немає, і не залишає історії:
після зміни моделі він нічого не оновить — тільки видалити базу разом із даними. Міграції — це
версіонований код змін схеми (`Up` / `Down`), що лежить у git поруч із кодом моделі: на будь-якій
машині й у Production `database update` доводить схему до потрібної версії, зберігаючи дані, а
`__EFMigrationsHistory` пам'ятає, що вже застосовано. Змішувати не можна: база, створена `EnsureCreated`,
не має історії, і перша ж міграція спробує створити таблиці повторно.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `grep EntityFramework src/Core/Core.csproj`, `dotnet list src/Core package` | порожньо — Core без EF |
| `git status` після `database update` | `Migrations/` у git, `*.db`, `*.db-shm`, `*.db-wal` — ігноруються |
| `rm src/Api/data/app.db*` → `database update` | `Applying migration '…_InitialCreate'`, три таблиці на місці |
| POST → Ctrl+C → `dotnet run` → GET `/api/v1/orders` | запис на місці (тест `Data_SurvivesApiRestart_OnTheSameDatabaseFile`) |
| Повторний ключ у БД | 409 `ProblemDetails`, без «UNIQUE» у відповіді |
| Маршрути тижня 10 | без змін: змінилась лише реєстрація в DI і конфігурація |
| `dotnet build` / `dotnet test` | 0 Warning(s) / Core.Tests 48 + Infrastructure.Tests 11 + Api.Tests 20 |

## Blazor-клієнт до власного Api (лабораторна 12)

`src/Web` — другий клієнт того самого Api поруч із Cli: браузерний інтерфейс для перегляду, створення,
редагування й видалення замовлень. Web **не посилається** ні на Core, ні на Infrastructure і не має рядка
підключення до БД: він знає лише базову адресу Api, маршрути `/api/v1/orders…` і формат JSON. Єдиним
джерелом даних і місцем виконання бізнес-правил лишаються Api і домен.

![Список замовлень після створення запису](docs/screenshots/lab12-orders-list.jpg)

### Де виконується код: Interactive Server

Шаблон: `dotnet new blazor -n Web -o src/Web -f net10.0 --interactivity Server --all-interactive`.
Режим відтворення задано **глобально** в `Components/App.razor` для `Routes` і `HeadOutlet`:
`new InteractiveServerRenderMode(prerender: false)` — тож усі сторінки інтерактивні без
`@rendermode` у кожній.

- Увесь C#-код компонентів (`Orders.razor`, `OrderEdit.razor`) і `OrdersApiClient` виконується **на сервері,
  у процесі Web** (порт 5090). У браузер не завантажується жодної .NET-збірки.
- Браузер отримує HTML і тримає з Web з'єднання **SignalR** (WebSocket, `/_blazor`): туди йдуть події
  (клік, введення), назад — дрібні зміни DOM (render batches). Обірване з'єднання показує `ReconnectModal`.
- Запити до Api робить **процес Web** через `HttpClient` — це виклик server-to-server, браузер його не бачить.
- `prerender: false`: сторінка не рендериться спершу статично, `OnInitializedAsync` виконується один раз
  (один GET до Api, а не два), до підключення SignalR видно стан «Завантаження…».

### Запуск: два процеси

```bash
# Термінал 1 — Api (профіль http: Development, міграції при старті, Scalar)
dotnet run --project src/Api --urls http://localhost:5080
# Термінал 2 — Web
dotnet run --project src/Web --urls http://localhost:5090
open http://localhost:5090/orders            # Blazor;  Scalar Api — http://localhost:5080/scalar/v1
curl -s http://localhost:5080/api/v1/orders     # перевірка контракту до UI
```

Порти зафіксовано в `Properties/launchSettings.json` обох проєктів (5080 і 5090), тож `--urls` можна
не писати. Порядок — спершу Api, потім Web (інакше Web покаже «Api недоступний», а після запуску Api —
кнопка «Спробувати ще раз»). Зайнятий порт: `lsof -ti tcp:5090 -sTCP:LISTEN | xargs kill`.

### Ключі конфігурації

| Проєкт | Ключ | Значення за замовчуванням | Змінна середовища |
|---|---|---|---|
| Web | `Api:BaseUrl` | `http://localhost:5080` (`src/Web/appsettings.json`) | `Api__BaseUrl` |
| Web | `Api:TimeoutSeconds` | `10` — тайм-аут `HttpClient` | `Api__TimeoutSeconds` |
| Api | `Cors:WebOrigin` | `http://localhost:5090` (`src/Api/appsettings.json`) | `Cors__WebOrigin` |
| Api | `ConnectionStrings:AppDb` | `Data Source=data/app.db` (тиждень 11) | `ConnectionStrings__AppDb` |

У `.razor` і `.cs` файлах Web немає жодної адреси (`grep -rn localhost src/Web --include='*.cs' --include='*.razor'`
— порожньо). `Program.cs` Web читає `Api:BaseUrl`, перевіряє, що це абсолютна http(s)-адреса, і реєструє
типізований клієнт: `AddHttpClient<OrdersApiClient>(c => { c.BaseAddress = …; c.Timeout = … })`.
На тижні 14 адреси підставить середовище розгортання — код не зміниться.

### Сторінки і виклики Api

| Сторінка | Маршрут UI | Виклик Api | Код відповіді |
|---|---|---|---|
| Головна (порти, стан Api) | `/` | `GET /health` | 200; немає відповіді → «недоступний» |
| Список | `/orders` | `GET /api/v1/orders?page=1&pageSize=10&sort=-createdAt` | 200; 400 (невідомий `sort`) |
| Список: пошук / сортування / сторінки | `/orders` | `GET /api/v1/orders?…&search=ноут&sort=-total` | 200 |
| Список: «Підтвердити» | `/orders` | `POST /api/v1/orders/{id}/confirm` | 200; 409 |
| Список: «Видалити» → діалог | `/orders` | `DELETE /api/v1/orders/{id}`, потім `GET /api/v1/orders?…` | 204; 404 |
| Нове замовлення | `/orders/new` | `POST /api/v1/orders` | 201; 400 |
| Редагування | `/orders/{id}` | `GET /api/v1/orders/{id}`, `PUT /api/v1/orders/{id}` | 200; 404; 400; 409 (не чернетка) |

### Обробка помилок

`OrdersApiClient` повертає сторінкам `ApiResult` / `ApiResult<T>` (`Ok`, `Message`, `Errors`, `StatusCode`) —
сторінки не ловлять винятків мережі й не розбирають статусів.

| Ситуація | Що бачить користувач |
|---|---|
| Api не запущений (`HttpRequestException`) | «Api недоступний. Перевірте, чи запущено src/Api.» + «Спробувати ще раз» |
| Api не відповів за `Api:TimeoutSeconds` | «Api не відповів за 10 с. Спробуйте ще раз.» |
| 404 на `/orders/O-NOPE` | «Замовлення O-NOPE не знайдено (Api повернув 404)…» замість форми |
| 400 `ValidationProblem` | «Дані не пройшли перевірку.» + перелік «Поле: повідомлення», і кожне повідомлення — біля свого поля |
| 409 (PUT підтвердженого) | одне загальне повідомлення домену: «Замовлення O-… вже підтверджено…» |
| 500 | «Сервер повернув 500. traceId: …» — без деталей |

Помилки 400 розкладає по полях компонент `ServerValidator`: ключ `Customer`, `Lines[0].Quantity` чи
`$.lines[0].quantity` він проходить по моделі форми, знаходить об'єкт і властивість
(`FieldIdentifier(model.Lines[0], "Quantity")`) і кладе повідомлення в `ValidationMessageStore` —
`<ValidationMessage For="() => line.Quantity" />` показує його так само, як помилку DataAnnotations.

![Помилки 400 від Api біля полів форми](docs/screenshots/lab12-validation-400.jpg)

Клієнтська перевірка — `EditForm` + `DataAnnotationsValidator` на `OrderFormModel` (обов'язковість, довжина,
межі чисел); вкладені рядки перевіряються завдяки `AddValidation()` і `[ValidatableType]` (.NET 10). Вона лише
для зручності: правило «клієнт — лише літери, цифри, дефіс» і «дата не в майбутньому» є тільки на сервері.
Щоб показати відповідь 400 на захисті, на формі є прапорець «Перевіряти на клієнті» — вимкнути, надіслати
порожні поля і `quantity = -1`.

### CORS

`src/Api/Program.cs`: політика `web` з origin із `Cors:WebOrigin`, `AllowAnyHeader`, `AllowAnyMethod`,
`app.UseCors("web")` — до `MapOrders()`.

```bash
curl -si -X OPTIONS http://localhost:5080/api/v1/orders -H "Origin: http://localhost:5090" \
  -H "Access-Control-Request-Method: PUT" | grep Access-Control    # Access-Control-Allow-Origin: http://localhost:5090
curl -si -X OPTIONS http://localhost:5080/api/v1/orders -H "Origin: http://evil.example" \
  -H "Access-Control-Request-Method: PUT" | grep Access-Control    # нічого — браузер заблокує
```

**Що саме блокує браузер без CORS.** Сторінка з origin `http://localhost:5090` і Api на
`http://localhost:5080` — різні origin (інший порт). Якщо `fetch`/`HttpClient` виконується **в браузері**
(Blazor WebAssembly, JS), браузер для PUT/DELETE чи `Content-Type: application/json` спершу шле preflight
`OPTIONS`; без `Access-Control-Allow-Origin` у відповіді він не надсилає сам запит, а для простого GET —
надсилає, але **не віддає відповідь коду сторінки** («blocked by CORS policy» у консолі). Сервер при цьому
запит міг і виконати: CORS захищає не Api, а користувача від чужих сторінок, і не замінює автентифікації.
**У моєму режимі InteractiveServer політика не потрібна**: до Api звертається процес Web, а не браузер,
CORS — механізм браузера, сервер його не перевіряє. Політика є, щоб той самий Api без змін обслужив
Blazor WebAssembly чи інший браузерний клієнт. Scalar працює без неї з тієї ж причини, що й curl: Scalar UI
віддає сам Api, тобто сторінка і запити мають **той самий origin** 5080.

### Додаткові завдання

1. **Видалення з підтвердженням.** Кнопка «Видалити» відкриває `ConfirmDialog` (модалка Bootstrap без JS,
   Escape — закрити, кнопка заблокована під час запиту). Після `204` сторінка повторно запитує поточну
   сторінку списку з Api — таблиця й лічильник оновлюються без перезавантаження. `404` — «вже видалене».
2. **Пошук і сортування на боці Api.** Новий параметр `sort` (`createdAt`, `id`, `customer`, `total`,
   префікс `-` — за спаданням; перелік — `CrossApp.Contracts.OrderSortKeys`), невідомий ключ → 400 `Sort`.
   `EfOrderStore` сортує в SQL у тому самому `SELECT`, що й `LIMIT/OFFSET`; сума — підзапит
   `SUM(CAST(UnitPrice AS REAL) * Quantity)` (SQLite не вміє `ORDER BY` для decimal, що зберігається як TEXT).
   Другий ключ — номер замовлення, щоб записи не перескакували між сторінками. UI лише складає рядок
   запиту: пошук із паузою 300 мс, клік по заголовку «Номер / Клієнт / Дата / Сума» — ▲/▼, сторінки по 10.
3. **Спільний проєкт `src/Contracts`.** `OrderResponse`, `SaveOrderRequest`, `PagedResponse<T>`,
   `OrderTotalResponse`, `OrderStatuses`, `OrderQuery`, `OrderSortKeys` переїхали з `Api/Contracts` у
   classlib без залежностей; Api і Web посилаються на нього, мапінг у домен лишився в Api (`OrderMapping`).
   Модель форми `OrderFormModel` — окремо, у Web (сетери, DataAnnotations, змінний список рядків).

   | Плюси | Мінуси |
   |---|---|
   | Назви й типи полів JSON узгоджує компілятор: перейменування в Api, яке зламало б Web, не збереться | Api і Web зв'язані на рівні збирання: зміна DTO вимагає перезібрати й **розгорнути обидва разом** |
   | Немає двох копій DTO, що розходяться («порожня таблиця без помилок» з типових помилок) | Спокуса додати в DTO логіку чи посилання на Core — тоді Web транзитивно отримає домен |
   | Константи маршрутів, параметрів і ключів сортування — одні для сервера й клієнта | Працює лише для .NET-клієнтів; JS чи мобільний клієнт усе одно читає OpenAPI |
   | Легко писати контрактні тести (`tests/Web.Tests`) | Версіонування: старий клієнт з новим Api (чи навпаки) треба тримати сумісними вручну — поля лише додавати |

   Висновок: для одного репозиторію і одночасного розгортання спільний проєкт вигідний; для публічного Api —
   краще генерувати клієнт з `/openapi/v1.json` і не зв'язувати збірки.
4. **Скасування запитів.** У кожної сторінки `CancellationTokenSource lifetimeCts`, який `Dispose()`
   скасовує, коли користувач іде зі сторінки, — відповідь не пишеться в мертвий компонент. Для списку
   ще й `loadCts`: кожна нова літера в пошуку скасовує попередні очікування й запит (у журналі Api на набір
   «ноут» — один GET). У формі `OnParametersSetAsync` скасовує завантаження попереднього `Id` при швидкому
   переході `/orders/A → /orders/B`. `OperationCanceledException` від власного токена — не помилка, нічого не показується.

### Виправлення в Api, знайдене через UI

Форма редагування надсилає `createdAt` назад без змін, і на машині з UTC+2 `PUT` отримував 400 «дата в
майбутньому»: сервер створює замовлення з **місцевим** часом (`GetLocalNow`), а валідатор порівнював дату з
UTC. Тепер `SaveOrderRequestValidator.NotInFuture` порівнює місцеву дату з місцевим «зараз», а дату з `Z` — з
UTC. Регресійний тест `Put_WithCreatedAtFromGet_Returns200_InServerTimeZoneAheadOfUtc` (годинник з поясом UTC+3)
падає на старому коді й проходить на новому.

### Тести

- `tests/Web.Tests` (новий): `OrdersApiClientTests` — 200 / 400 / 404 / 409 / 500 / тіло не JSON /
  Api не запущений / тайм-аут / скасування сторінкою, кодування рядка запиту і `id`; `OrderFormTests` —
  розкладання ключів 400 по полях, DataAnnotations, мапінг форми; `WebToApiContractTests` — справжній
  `OrdersApiClient` проти справжнього Api в пам'яті (`WebApplicationFactory`, SQLite): порожній список →
  створення → таблиця, редагування через форму, ключі 400 лягають на поля форми, 404, 409, видалення,
  пошук і сортування сервером. (`extern alias ApiHost`: у .NET 10 і Api, і Web мають публічний `Program`.)
- `Api.Tests/WebClientSupportTests`: CORS (дозволений origin, інший порт / схема / домен, origin з конфігурації),
  сортування, 400 для невідомого `sort`, регресія дати.
- `Core.Tests`, `Infrastructure.Tests`: сортування в пам'яті й у SQL.

### Самоперевірка

| Перевірка | Результат |
|---|---|
| `localhost` у `.razor` / `.cs` Web | немає — адреса лише в `appsettings.json` |
| `dotnet list src/Web reference` | лише `../Contracts/Contracts.csproj`; EF/SQLite серед пакетів Web немає |
| Створений через UI запис — у Scalar / curl; створений через curl — у UI | так (тест `EmptyList_ThenCreate_ThenListShowsSumAndDate`, ручна перевірка) |
| Перезапуск Api — дані на місці | так, SQLite (тиждень 11) |
| Зупинений Api | «Api недоступний. Перевірте, чи запущено src/Api.» |
| Невалідна форма без клієнтської перевірки | 400 → помилки біля полів + перелік |
| Журнал Api при створенні | `POST /api/v1/orders - 201`, далі `GET /api/v1/orders?… - 200` |
| `dotnet build` / `dotnet test` | 0 Warning(s) / Core 52 + Infrastructure 12 + Api 33 + Web 31 = 128 passed |

## Рефакторинг за шарами, контракти API, .editorconfig (лабораторна 13)

Тиждень без нової функціональності: структура, контракти й стиль. Гілка `refactor/lab13`, малі коміти
(форматування окремо від перенесень, перенесення окремо від перейменувань), після кожного — `dotnet test`.

### Що перенесено, видалено, перейменовано

| Тип | Було | Стало | Чому |
|---|---|---|---|
| Реєстрація EF (`AddDbContext`, `UseSqlite`, `Migrate`) | `src/Api/Program.cs` | `src/Infrastructure/DependencyInjection.cs` (`AddOrderPersistence`, `InitializeOrderDatabase`) | Api більше не імпортує `Microsoft.EntityFrameworkCore`; деталі сховища — в Infrastructure |
| Розпізнавання дубля ключа SQLite | `Api/Errors/UniqueConstraintExceptionHandler` (розбирав `SqliteException`) | `EfOrderStore.AddAsync` кидає `Core.DuplicateOrderException` | Api не має знати про коди помилок SQL; обробник видалено |
| `DomainValidationException`, `DuplicateOrderException` | — | `src/Core/` | 400 і 409 розрізняються типом доменного винятку, а не здогадками в Api |
| `Order.CreateDraft` | збирання замовлення в `OrderMapping.ToNewOrder` (Api) | `src/Core/Domain/Order.cs` | інваріанти й перетворення `ArgumentException` → `DomainValidationException` — у домені |
| `SynchronizedOrderStore` + 3 його тести | `src/Core/Storage/` | **видалено** | адаптер Api тижня 10; з тижня 11 Api працює через `EfOrderStore`, викликів не було |
| `AppLog.Warn` | `src/Cli/AppLog.cs` | **видалено** | жодного виклику |
| `Core/Dto/.gitkeep` | | **видалено** | тека не порожня |
| `OrderMapping` | `Api/Contracts/` (ns `Api.Contracts`) | `Api/Mapping/` | плутався з проєктом `src/Contracts` |
| `ListOrdersQuery` | `Api/Contracts/` | `Api/Endpoints/` | модель прив'язки параметрів маршруту — поруч із маршрутом |
| `Core.Reports.OrderRow` | | `OrderReportRow` | збігався з EF-моделлю `Infrastructure.Persistence.OrderRow` |
| `AsyncOrderStoreTests` | | `OrderPageQueryTests` | після видалення адаптера там лишились тести сторінок і `Revise` |
| `Nullable`, `ImplicitUsings` у 10 csproj | кожен csproj | `Directory.Build.props` | одне місце для спільних налаштувань |

Закоментованих блоків «щоб не забути» в коді немає. `[Obsolete]` не знадобився: усе непотрібне видалено,
історія лишилась у git. Кількість тестів: 128 → 169 (−3 разом із `SynchronizedOrderStore`, +44 нових).

### Єдиний формат помилок (RFC 9457)

`AddProblemDetails` (+ `instance` = шлях запиту), `UseExceptionHandler`, `UseStatusCodePages`;
JSON — явно `JsonNamingPolicy.CamelCase`. Статуси:

| Код | Коли | Хто формує |
|---|---|---|
| 400 | тіло не розібралося / порушені правила полів / `DomainValidationException` | `BadRequestExceptionHandler`, `ValidationFilter<T>`, `DomainExceptionHandler` |
| 404 | немає запису з таким `id` / невідомий маршрут | `TypedResults.Problem(404, title, detail)` / `UseStatusCodePages` |
| 409 | дія недопустима в поточному стані (`DomainException`), дубль номера (`DuplicateOrderException`) | `DomainExceptionHandler` |
| 500 | усе інше — без типу винятку, стека й шляхів, лише `traceId` | `UnhandledExceptionHandler` |

```bash
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customer":"","lines":[{"productId":"","productName":"Цемент","unitPrice":185,"quantity":-1}]}'
# HTTP/1.1 400 Bad Request
# Content-Type: application/problem+json
# {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Дані не пройшли перевірку.",
#  "status":400,"instance":"/api/v1/orders","errors":{"Customer":["Клієнт обов'язковий."],
#  "Lines[0].ProductId":["Ідентифікатор товару обов'язковий."],"Lines[0].Quantity":["Кількість має бути більшою за нуль."]},
#  "traceId":"00-…-00"}

curl -i http://localhost:5080/api/v1/orders/O-NOPE0000
# HTTP/1.1 404 Not Found
# Content-Type: application/problem+json
# {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Замовлення не знайдено.","status":404,
#  "detail":"Немає замовлення з номером O-NOPE0000.","instance":"/api/v1/orders/O-NOPE0000","traceId":"00-…-00"}
```

Web (`OrdersApiClient`) розбирає саме цей формат (`ProblemResponse`): `errors` → поля форми, `detail` → банер 409,
`traceId` → повідомлення про 500; тексту винятку Api не віддає взагалі.

### Версія контракту: /api/v1

Усі маршрути — під `/api/v1/orders` (`CrossApp.Contracts.ApiVersions`, одна константа для Api і Web).
Що буде з v1 після змін контракту:

- **сумісні** зміни (нове необов'язкове поле у відповіді, новий маршрут, новий необов'язковий параметр) — у v1,
  клієнти їх просто ігнорують;
- **несумісні** (перейменування чи видалення поля, інший тип, інший сенс коду відповіді) — лише у новій групі
  `/api/v2/…`, що з'являється **поруч**; v1 працює без змін, доки ним користуються клієнти, і прибирається
  після оголошеного терміну підтримки (заголовки `Deprecation`/`Sunset`);
- неверсійованого `/api/orders` немає (тест `UnversionedRoute_Returns404_VersionedReturns200`).

### .editorconfig, аналізатори

`.editorconfig` у корені (поруч із `.sln`): utf-8, LF, 4 пробіли (2 — для json/yml/csproj/props),
`file_scoped` namespace, `System.*` using першими, `_camelCase` для приватних полів, CA1001 і IDE0005 — warning.
`Directory.Build.props`: `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors`.
Що це змінило в коді: прибрано 5 зайвих `using`, вирівняно ініціалізатор у `BadRequestExceptionHandler`,
`StartsWith("--", Ordinal)`, `int.Parse(…, InvariantCulture)`, пошук у `OrderPageQuery` через
`Contains(…, OrdinalIgnoreCase)`, `FailureAsync` — static, імена параметрів `IExceptionHandler`, доповнено XML-коментарі.
Свідомі винятки (з причиною в `.editorconfig` чи `#pragma`): CA1848/CA1873 — suggestion; CA1716 у Web
(тека `Shared` з шаблону Blazor); у тестах CA1707/CA2007/CA1861; `ToUpper()` в EF-запиті — це вираз для SQL.

### Перевірка

```bash
dotnet list src/Core/Core.csproj reference      # There are no Project to Project references
dotnet list src/Core/Core.csproj package        # [net10.0]/[net8.0]: No packages were found
dotnet format --verify-no-changes               # код повернення 0
dotnet restore && dotnet build -warnaserror && dotnet test   # 0 Warning(s); 70 + 17 + 37 + 45 = 169 passed
dotnet test --filter ArchitectureTests          # «вартові» шарів
```

Технічний борг, що лишився:

1. `Core.Configuration.AppOptions` (сховище й журнал Cli) живе в Core, хоча потрібен лише Cli — перенесення
   вимагає окремого `Cli.Tests` для `StorageOptionsTests`.
2. Cli має власне файлове сховище (`FileOrderStore`, JSON), а Api — SQLite: два джерела даних для тих самих
   замовлень. Наступний крок — Cli → Infrastructure або Cli як HTTP-клієнт Api.
3. Ключі `errors` з домену (`DomainValidationException`) — у термінах сутності (`CustomerId`), а FluentValidation —
   у термінах DTO (`Customer`): для форми Web вони збігаються лише для рядків (`Lines[0].Quantity`).

## Предметна область

**Замовлення** — оформлення замовлень клієнтів і підрахунок їхніх сум.

| Сутність | Призначення |
|---|---|
| `Customer` | клієнт, який оформлює замовлення |
| `Product` | товар з ціною, доступний до замовлення |
| `Order` | замовлення клієнта (дата, статус, підсумкова сума) |
| `OrderLine` | рядок замовлення: товар, кількість, ціна на момент продажу |

Домен обрано на першому тижні й не змінюється до кінця семестру.

## Збірка і запуск

```bash
dotnet build                                   # усе рішення, обидва TFM
dotnet build src/Core/Core.csproj              # лише бібліотека
dotnet run --project src/Cli -f net10.0        # запуск застосунку
dotnet run --project src/Cli -f net10.0 -- --env --json   # середовище одним рядком JSON
```

Обидва проєкти багатоцільові, тому `-f` обовʼязковий: без нього `dotnet run`
відповідає «Your project targets multiple frameworks», а `dotnet publish` —
помилкою `NETSDK1129`.

`dotnet run --project src/Core` не працює і не має працювати: classlib не має
точки входу `Main`, її результат — `Core.dll` для інших проєктів.

## Multi-targeting

`src/Core/Core.csproj` містить `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`,
тому бібліотека компілюється двічі, і в `bin/Debug/` з'являються два підкаталоги:

```
src/Core/bin/Debug/net8.0/Core.dll
src/Core/bin/Debug/net10.0/Core.dll
```

Хоча встановлено лише runtime .NET 10, збірка під net8.0 вдалася: для компіляції
потрібен не runtime, а targeting pack `Microsoft.NETCore.App.Ref` 8.0.x, який
`dotnet restore` завантажує з NuGet.

Відмінність між TFM показано умовною компіляцією в `EnvironmentInfo`:

```csharp
#if NET10_0_OR_GREATER
    private const string TargetFrameworkNote = "збірка під net10.0";
#else
    private const string TargetFrameworkNote = "збірка під net8.0";
#endif
```

Cli залишається на `net10.0`, тому при збірці solution обирається `net10.0`-варіант
бібліотеки, і у виводі видно рядок «збірка під net10.0».

### Різниця у виводі між двома TFM

`Cli` теж багатоцільовий (`net8.0;net10.0`), тому застосунок збирається й
запускається під обидва фреймворки. У системі встановлено лише runtime .NET 10,
тож для net8.0 є два робочі шляхи.

**1. Запустити net8.0-збірку на наявному runtime .NET 10** (roll-forward):

```bash
DOTNET_ROLL_FORWARD=Major dotnet run --project src/Cli -f net8.0
```

Без змінної команда завершиться повідомленням «You must install or update .NET»,
бо збірка просить саме `Microsoft.NETCore.App 8.0.0`.

**2. Self-contained публікація зі справжнім runtime .NET 8** (runtime pack
завантажується з NuGet):

```bash
dotnet publish src/Cli -c Release -f net8.0  -r osx-arm64 --self-contained true -o /tmp/sc8
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64 --self-contained true -o /tmp/sc10
/tmp/sc8/Cli
/tmp/sc10/Cli
```

Порівняння трьох запусків:

| Рядок | net8.0 на runtime 10 | net8.0 self-contained | net10.0 |
|---|---|---|---|
| `TFM бібліотеки Core` | `збірка під net8.0` | `збірка під net8.0` | `збірка під net10.0` |
| `Runtime` | `.NET 10.0.11` | `.NET 8.0.30` | `.NET 10.0.11` |
| `ОС` | `macOS 26.4.1` | `Darwin 25.4.0 ... RELEASE_ARM64_T6020` | `macOS 26.4.1` |

Перший стовпець показує, що `TargetFrameworkNote` обирає **компілятор**, а не
runtime: значення `збірка під net8.0` зберігається навіть тоді, коли код виконує
.NET 10. Директива `#if` спрацювала один раз під час збірки.

Третій рядок — несподіваний побічний результат. `RuntimeInformation.OSDescription`
повернув **різні рядки для того самого коду на тій самій машині**: .NET 8 віддає
сирий рядок з `uname`, .NET 10 — оброблений `macOS 26.4.1`. Причому різниця
зʼявляється лише в self-contained варіанті, тобто залежить саме від версії
runtime, а не від TFM збірки. Змінилася не наша логіка, а реалізація API
всередині .NET.

Це найкращий практичний аргумент на користь multi-targeting: код компілюється під
обидва TFM без жодної помилки, але **поводиться по-різному**, і виявити це можна
лише реальним запуском під кожен цільовий фреймворк, а не самою лише успішною
збіркою.

## Публікація

```bash
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64  --self-contained true
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64  --self-contained false
dotnet publish src/Cli -c Release -f net10.0 -r linux-x64  --self-contained true
```

Розмір каталогу:

```bash
du -sh src/Cli/bin/Release/net10.0/osx-arm64/publish
```

### Self-contained vs framework-dependent

**Self-contained** публікація містить код застосунку, його залежності **і копію
.NET runtime** для конкретного RID. Застосунок працює на машині без встановленого
.NET, але каталог важить десятки мегабайтів і придатний лише для однієї платформи.

**Framework-dependent** публікація містить лише код застосунку і залежності, без
runtime. Каталог у сотні разів менший, але на цільовій машині має бути
встановлений сумісний .NET 10.

| RID | Режим | Розмір publish | Байтів | Файлів | Потрібен runtime |
|---|---|---|---|---|---|
| `osx-arm64` | self-contained | 78 МіБ | 81 882 458 | 193 | ні |
| `osx-arm64` | framework-dependent | 162 КіБ | 165 407 | 7 | так (.NET 10) |
| `linux-x64` | self-contained | 79 МіБ | 82 639 142 | 194 | ні |
| `osx-arm64` | self-contained + `PublishSingleFile` | 72 МіБ | 75 344 776 | 3 | ні |
| `osx-arm64` | self-contained + `SingleFile` + `Trimmed` | 13 МіБ | 13 425 220 | 3 | ні |

Self-contained каталог більший за framework-dependent приблизно у **495 разів**,
хоча власного коду в обох однаково — близько 16 КБ (`Cli.dll` 6 КБ + `Core.dll` 10 КБ).
Уся різниця — це runtime.

### Запуск з каталогу publish

```bash
cd src/Cli/bin/Release/net10.0/osx-arm64/publish
./Cli
```

Вивід збігається з `dotnet run`, змінюються лише рядки `Каталог` і `Поточний каталог`.

На цій машині .NET встановлено через Homebrew
(`/opt/homebrew/Cellar/dotnet/10.0.400/libexec`), а не в типовому
`/usr/local/share/dotnet`, тому framework-dependent бінарник сам runtime не
знаходить і завершується повідомленням «You must install .NET to run this
application». Запуск відбувається після вказання шляху:

```bash
DOTNET_ROOT=/opt/homebrew/Cellar/dotnet/10.0.400/libexec ./Cli
# або
dotnet Cli.dll
```

Self-contained бінарник із того самого коду запускається без жодних змінних
середовища — у цьому і полягає практична різниця між режимами.

На Linux після копіювання бінарника може знадобитися `chmod +x ./Cli`.

## Середовище

| Параметр | Значення |
|---|---|
| ОС | macOS 26.4.1 (Darwin 25.4.0), Apple Silicon |
| RID | `osx-arm64` |
| .NET SDK | 10.0.400 |
| Runtime | .NET 10.0.11 |
| TFM | Core: `net8.0;net10.0`, Cli: `net10.0` |
| Редактор | Visual Studio Code 1.134.0 + C# Dev Kit |

## Додаткові завдання (лабораторна 2)

### 1. `PublishSingleFile`

```bash
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64 --self-contained true -p:PublishSingleFile=true
```

Замість 193 файлів у каталозі залишаються 3: виконуваний `Cli` і два файли
символів `.pdb` (їх можна прибрати через `-p:DebugType=none`). Застосунок
запускається і дає той самий вивід.

Розмір — 71,8 МіБ проти 78,1 МіБ у звичайної self-contained публікації.
Стисненням це **не** пояснюється: у .NET воно типово вимкнене. Різниця в ~6 МБ
виникає тому, що в бандл не потрапляють діагностичні нативні компоненти
(`libmscordaccore.dylib`, `libmscordbi.dylib`, `createdump` — разом 4,6 МБ),
а також окремі `Cli.deps.json` і `Cli.runtimeconfig.json`, які вбудовуються
всередину.

Стиснення вмикається окремим ключем і дає значно більший ефект:

```bash
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64 --self-contained true \
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
```

| Варіант | Байтів | |
|---|---|---|
| self-contained, 193 файли | 81 882 458 | 78,1 МіБ |
| single-file, типово | 75 320 292 | 71,8 МіБ |
| single-file + compression | 33 503 028 | **32,0 МіБ** |

Платою за стиснення є довший перший запуск: вміст розпаковується в памʼять.

### 2. `PublishTrimmed`

```bash
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64 --self-contained true \
    -p:PublishSingleFile=true -p:PublishTrimmed=true
```

Розмір падає з 72 МіБ до **13 МіБ** (у 5,6 раза), але збірка видає попередження:

```
warning IL2026: Using member 'System.Text.Json.JsonSerializer.Serialize<TValue>(...)'
which has 'RequiresUnreferencedCodeAttribute' can break functionality when trimming
```

Попередження виявилося не теоретичним. Звичайний режим працює, а режим `--json` падає:

```
$ ./Cli --json
Unhandled exception. System.InvalidOperationException: Reflection-based serialization
has been disabled for this application.
```

Причина: trimming видаляє код, на який немає статичних посилань. `JsonSerializer`
у режимі відображення (reflection) звертається до типів під час виконання, тому
аналізатор не може довести, що вони потрібні, — і вони зникають зі збірки. Саме
тому trimming небезпечний для коду з рефлексією. Правильне вирішення — source
generator (`JsonSerializerContext`) замість reflection-based серіалізації.

### 3. Запуск publish під чужу RID

```
$ file /tmp/pub-linux/Cli
ELF 64-bit LSB pie executable, x86-64, ... for GNU/Linux 3.2.0, stripped
$ /tmp/pub-linux/Cli
exec format error
```

Публікація під `linux-x64` дає ELF-бінарник для x86-64. macOS (Mach-O, arm64) не
може його запустити: помиляється не .NET, а завантажувач ядра, який не впізнає
формат файлу. Це наочно пояснює, чому self-contained публікація прив'язана до RID.

## Додаткові завдання (лабораторна 1)

### Self-contained публікація під дві RID

| RID | Розмір каталогу `publish` | Байтів | Файлів |
|---|---|---|---|
| `osx-arm64` | 79 MiB | 81 864 607 | 191 |
| `linux-x64` | 80 MiB | 82 621 287 | 192 |

Різниця — близько 0,7 МБ (≈0,9 %). Обидва каталоги важать під 80 МБ, бо
self-contained складання тягне із собою весь runtime і базові бібліотеки:
власного коду там лише кілька кілобайт.

### Прапорець `--json`

Якщо серед аргументів є `--json`, застосунок виводить ті самі дані одним рядком
через `System.Text.Json` (`JsonNamingPolicy.CamelCase`), інакше — таблицею.
Обидва режими читають один і той самий `EnvironmentReport`, тож формати
не можуть розійтися між собою.

### Запуск у контейнері

```bash
docker run --rm -v ${PWD}:/src -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
    dotnet run --project src/Cli
```

| Рядок | macOS (локально) | Контейнер |
|---|---|---|
| `ОС` | `macOS 26.4.1` | `Ubuntu 24.04.5 LTS` |
| `Архітектура` | `Arm64` | `Arm64` |
| `RID` | `osx-arm64` | `linux-arm64` |
| `Runtime` | `.NET 10.0.11` | `.NET 10.0.12` |

Змінилися ОС, RID і шляхи, але архітектура залишилась `Arm64`, бо контейнер
використовує процесор хоста. Вихідний код не змінювався жодного рядка.

## Коротко: мінімум команд

Усе з кореня `CrossApp`. Чотирьох команд достатньо, щоб зібрати, запустити,
опублікувати і запустити з публікації:

```bash
dotnet build
dotnet run --project src/Cli -f net10.0
dotnet publish src/Cli -c Release -f net10.0 -r osx-arm64 --self-contained true
./src/Cli/bin/Release/net10.0/osx-arm64/publish/Cli
```

Замініть `osx-arm64` на свою RID (`win-x64`, `linux-x64`) — див. `dotnet --info`.

Ще дві, якщо потрібно показати структуру рішення і результат multi-targeting:

```bash
dotnet sln list                 # два проєкти: Cli і Core
ls src/Core/bin/Debug           # два підкаталоги: net8.0 і net10.0
```


cd /Users/admin/LNU/lab_KPP/CrossApp && git switch main && dotnet build -f net10.0

dotnet run --project src/Cli -f net10.0

dotnet run --project src/Cli -f net10.0 -- data/sample.csv

неіснуючий
dotnet run --project src/Cli -f net10.0 -- data/nope.csv; echo "код виходу: $?"

додаткові
dotnet run --project src/Cli -f net10.0 -- data/sample.json

dotnet run --project src/Cli -f net10.0 -- README.md


dotnet build -f net8.0


різнорідні рядки за префіксом
dotnet run --project src/Cli -f net10.0 -- --mixed
Один файл, два типи: P — товар, C — клієнт. Один switch повертає два різні типи результату. 5 товарів, 5 клієнтів, 4 помилки.

cat -n data/mixed.csv


статистика імпорту
dotnet run --project src/Cli -f net10.0 | tail -1


в DomainDemo.cs рядок order.Status = OrderStatus.Draft;


dotnet build
dotnet build -f net8.0
dotnet run --project src/Cli -f net10.0 -- --domain


dotnet run --project src/Cli -f net10.0 -- --domain


/Users/admin/LNU/lab_KPP/CrossApp/src/Cli/bin/Debug/net10.0/data/orders.json

dotnet run --project src/Cli -f net10.0
rm -rf src/Cli/bin/Debug/net10.0/data
dotnet run --project src/Cli -f net10.0 -- --file
cat src/Cli/bin/Debug/net10.0/data/orders.json
dotnet list package



rm -rf src/Cli/bin/Debug/net10.0/logs
dotnet run --project src/Cli -f net10.0 -- --events

dotnet run --project src/Cli -f net10.0 -- --events --file --cache

dotnet run --project src/Cli -f net10.0

dotnet run --project src/Cli -f net10.0




dotnet build
Основні звіти
dotnet run --project src/Cli -f net10.0 -- report-top
dotnet run --project src/Cli -f net10.0 -- report-orders
dotnet run --project src/Cli -f net10.0 -- report-expensive
dotnet run --project src/Cli -f net10.0 -- report-groups
dotnet run --project src/Cli -f net10.0 -- report-months
dotnet run --project src/Cli -f net10.0 -- report-products
dotnet run --project src/Cli -f net10.0 -- report-sum
Відкладене виконання
dotnet run --project src/Cli -f net10.0 -- report-deferred
Порожнє джерело
dotnet run --project src/Cli -f net10.0 -- report-sum --empty
dotnet run --project src/Cli -f net10.0 -- report-expensive --empty
Звіти з файловим сховищем (прапорець --file не стає назвою звіту)
dotnet run --project src/Cli -f net10.0 -- report-groups --file
Додаткові завдання
dotnet run --project src/Cli -f net10.0 -- report-customers
dotnet run --project src/Cli -f net10.0 -- report-join
dotnet run --project src/Cli -f net10.0 -- report-query
dotnet run --project src/Cli -c Release -f net10.0 -- report-bench
Перелік усіх підкоманд
dotnet run --project src/Cli -f net10.0 -- report

 
відкладене DeferredScenario.cs.

EnumerableExtensions.cs -своє Топ-N

ReportService.cs, метод ByStatusQuery (from … group … into g … select), поруч із ByStatus






dotnet run --project src/Cli -f net10.0 -- import-orders
dotnet run --project src/Cli -f net10.0 -- import-orders --repeat
dotnet run --project src/Cli -f net10.0 -- import-orders nope.json




4. dotnet run --project src/Cli -f net10.0 -- import-orders --big=600000 --timeout=2000
dotnet run --project src/Cli -f net10.0 -- import-orders --big=600000

5. dotnet run --project src/Cli -f net10.0 -- import-orders data/orders-broken.json

6. dotnet test
dotnet test --logger "console;verbosity=normal"

1. dotnet run --project src/Cli -f net10.0 -- import-orders --stream

2. dotnet test --filter "FullyQualifiedName~WithTimeoutAsync"

3. dotnet run --project src/Cli -f net10.0 -- import-orders --big=200000

4. dotnet test --collect:"XPlat Code Coverage"



1)
dotnet run --project src/Cli -f net10.0 -- export
dotnet run --project src/Cli -f net10.0 -- export data/export-demo.json
dotnet run --project src/Cli -f net10.0 -- import
/
2)
src/Cli/AppConfiguration.cs — SetBasePath(AppContext.BaseDirectory).
src/Core/Configuration/AppOptions.cs — StorageOptions.ResolveFullPath: тут Path.Combine від базового каталогу і GetFullPath.
src/Cli/Samples.cs

3) git ls-files src/Cli

4) 
dotnet run --project src/Cli -f net10.0 -- config
CROSSAPP_DATA_PATH=/tmp/crossapp-demo dotnet run --project src/Cli -f net10.0 -- export
ls /tmp/crossapp-demo



5)  Secret читається з user-secrets або env; запуск з довільного cwd працює
Секрет з user-secrets (профіль Development):

dotnet user-secrets list --project src/Cli
dotnet run --project src/Cli -f net10.0 -- config
Очікувано: ApiKey: присутній, довжина N і шлях до secrets.json у рядку user-secrets. Перша команда показує значення ключа на екрані, тому на захисті краще показати тільки другу.

Секрет зі змінної середовища (у Production user-secrets не підключаються):

CROSSAPP_ENVIRONMENT=Production dotnet run --project src/Cli -f net10.0 -- config
CROSSAPP_ENVIRONMENT=Production CROSSAPP_Integration__ApiKey=demo-key dotnet run --project src/Cli -f net10.0 -- config
Перша команда виведе ApiKey: не заданий, друга — присутній, довжина 8.

Запуск з довільного каталогу. Спочатку з кореня:

dotnet run --project src/Cli -f net10.0 -- config
Потім з src/Cli:

cd src/Cli && dotnet run -f net10.0 -- config
Потім з /tmp, запуском самої dll:

cd /tmp && dotnet /Users/admin/LNU/lab_KPP/CrossApp/src/Cli/bin/Debug/net10.0/Cli.dll config


7) 
dotnet build
dotnet test
git log --oneline -1

~/.microsoft/usersecrets/a9d42de8-71ce-444c-b739-624d0da6e95d/secrets.json



rm -rf src/Cli/bin/Debug/net10.0/data
rm -rf bin/Debug/net10.0/data
rm -rf /Users/admin/LNU/lab_KPP/CrossApp/src/Cli/bin/Debug/net10.0/data
dotnet run --project /Users/admin/LNU/lab_KPP/CrossApp/src/Cli -- import

dotnet run --project /Users/admin/LNU/lab_KPP/CrossApp/src/Cli -- export

dotnet run --project src/Cli -- import

dotnet run --project src/Cli -- import --sample

cd src/Cli && dotnet run -- export

cd /tmp && dotnet run --project /Users/admin/LNU/lab_KPP/CrossApp/src/Cli -- export

cd /Users/admin/LNU/lab_KPP/CrossApp/src/Cli && dotnet run -- export



dotnet test
dotnet run --project src/Cli -- report-top
git branch --show-current && git log --oneline -1

dotnet test tests/Api.Tests --filter UnexpectedError_Returns500_WithoutDetails

{
  "customer": "C-001",
  "lines": [
    { "productId": "P-001", "productName": "Ноутбук Lenovo", "unitPrice": 24999, "quantity": 1 }
  ]
}

git branch --show-current && git log --oneline -1









1. Міграція InitialCreate
git ls-files src/Infrastructure/Migrations

git clone -q . /tmp/crossapp-clean && cd /tmp/crossapp-clean

dotnet ef database update --project src/Infrastructure --startup-project src/Api

sqlite3 src/Api/data/app.db ".tables"

2.CRUD Api читає і пише в SQLite,

dotnet run --project src/Api
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" -d '{"customer":"C-001","lines":[{"productId":"P-001","productName":"Ноутбук Lenovo","unitPrice":24999,"quantity":1}]}'

sqlite3 -header -column src/Api/data/app.db "SELECT * FROM Orders; SELECT * FROM OrderLines;"

curl -s http://localhost:5080/api/v1/orders

3. Зв'язок 1:N описаний у моделі

sqlite3 src/Api/data/app.db ".schema OrderLines"

OrderRow.cs: OrderRow.Lines, OrderLineRow.OrderId і OrderLineRow.Order.

AppDbContext.cs:32: HasMany(...).WithOne(...).HasForeignKey(...).OnDelete(Cascade).

Міграція: InitialCreate.cs:28 — CreateTable("OrderLines"). У ньому:
table.ForeignKey з ReferentialAction.Cascade на рядках 45–50;
унікальний індекс на рядку 53.

4. Рядок підключення береться з конфігурації, шлях будується через Path
dotnet ef dbcontext info --project src/Infrastructure --startup-project src/Api

dotnet test tests/Infrastructure.Tests --filter SqliteConnectionStringsTests

appsettings.json:10: ConnectionStrings:AppDb.
Program.cs:47-49: GetConnectionString("AppDb") і ContentRootPath.
SqliteConnectionStrings.cs:26-30: Path.Combine, Path.GetFullPath і Directory.CreateDirectory.

5. DbContext Scoped, сховище за інтерфейсом з Core, Core без EF Core
dotnet list src/Core package

dotnet list src/Infrastructure package

Core.csproj: жодного PackageReference.
Infrastructure.csproj: пакети EF і посилання на Core.
Program.cs:47: AddDbContext<AppDbContext>(..., contextLifetime: ServiceLifetime.Scoped, ...).
Program.cs:55: AddScoped<IAsyncOrderStore, EfOrderStore>().
Сам інтерфейс IAsyncOrderStore лежить у src/Core/Abstractions. Клас EfOrderStore його реалізує.


6. *.db у .gitignore,
git check-ignore -v src/Api/data/app.db




dotnet run --project src/Api --urls http://localhost:5080
dotnet run --project src/Web --urls http://localhost:5090











```bash
dotnet run --project src/Api --urls http://localhost:5080
dotnet run --project src/Web --urls http://localhost:5090
```

### 1. Список записів з Api; створення і редагування працюють end-to-end до БД

```bash
curl -s http://localhost:5080/api/v1/orders
sqlite3 -header -column src/Api/data/app.db "select * from Orders; select * from OrderLines;"
```

Scalar: http://localhost:5080/scalar/v1

Почати з порожньої БД (Api у Development сам застосує міграцію під час старту):

```bash
rm -f src/Api/data/app.db src/Api/data/app.db-shm src/Api/data/app.db-wal
```

### 2. Обробка 400, 404 і недоступного Api видима користувачеві

400 — невалідне тіло запиту:

```bash
curl -s -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customer":"","lines":[{"productId":"","productName":"Цемент","unitPrice":185,"quantity":-1}]}'
```

404 — неіснуючий id: http://localhost:5090/orders/O-NOPE0000

У коді показати:

- `src/Web/Services/OrdersApiClient.cs`:
  - рядок 86 — `catch (HttpRequestException)`, тобто недоступний Api;
  - рядок 80 — тайм-аут;
  - рядки 108 / 111 / 113 — обробка 400 / 404 / 409.
- `src/Web/Components/Shared/ServerValidator.cs` — `DisplayErrors` (рядок 46) і `Resolve` (рядок 79): ключ `Lines[0].Quantity` перетворюється на конкретне поле форми.
- `src/Web/Components/Pages/OrderEdit.razor`:
  - рядок 23 — блок «не знайдено»;
  - рядок 271 — виклик `DisplayErrors`;
  - рядки 70 і 72 — `DataAnnotationsValidator` і `ServerValidator`;
  - рядок 127 — `ValidationMessage` біля поля кількості.

Тести:

```bash
dotnet test tests/Web.Tests --filter "FullyQualifiedName~OrdersApiClientTests"
dotnet test tests/Web.Tests --filter "FullyQualifiedName~WebToApiContractTests"
```

### 4. Базова адреса Api і CORS-origin у конфігурації та README

Свій origin — у відповіді є `Access-Control-Allow-Origin: http://localhost:5090`:

```bash
curl -si -X OPTIONS http://localhost:5080/api/v1/orders -H "Origin: http://localhost:5090" -H "Access-Control-Request-Method: PUT"
```

Чужий origin — заголовка `Access-Control-Allow-Origin` немає:

```bash
curl -si -X OPTIONS http://localhost:5080/api/v1/orders -H "Origin: http://evil.example" -H "Access-Control-Request-Method: PUT"
```

Адресу Api можна підмінити без зміни коду:

```bash
Api__BaseUrl=http://localhost:5999 dotnet run --project src/Web
```

У коді показати:

- `src/Web/appsettings.json:11` — `Api:BaseUrl`;
- `src/Web/Program.cs:19` — читання `Api:BaseUrl`, рядок 30 — `AddHttpClient<OrdersApiClient>`, рядок 32 — `BaseAddress`;
- `src/Api/appsettings.json:16` — `Cors:WebOrigin`;
- `src/Api/Program.cs:70–75` — `AddCors`, рядок 91 — `UseCors`, рядок 101 — `MapOrders` (CORS підключено перед маршрутами);
- README, розділ «Blazor-клієнт до власного Api (лабораторна 12)», підрозділи «Ключі конфігурації» та «CORS».

### 5. Обраний режим Blazor названий і пояснений; Web не залежить від Infrastructure

Web посилається лише на `Contracts`:

```bash
dotnet list src/Web reference
```

Серед пакетів Web немає EF Core і SQLite (команда нічого не виводить):

```bash
dotnet list src/Web package --include-transitive | grep -i -E "entity|sqlite"
```

У коді показати:

- `src/Web/Components/App.razor:14, 18, 29` — глобальний `InteractiveServerRenderMode(prerender: false)`;
- `src/Web/Web.csproj:14` — єдине посилання, на `Contracts`;
- `src/Web/Program.cs`, рядки 1–9 — коментар про режим і відсутність доступу до БД;
- README — підрозділ «Де виконується код: Interactive Server».

### 6. dotnet build і dotnet test зелені; коміт lab12

```bash
dotnet build
dotnet test
```

### Дод. 1. Видалення з підтвердженням і оновлення списку без перезавантаження

У браузері: http://localhost:5090/orders → «Видалити» на будь-якому рядку → відкриється діалог із номером, клієнтом і сумою → «Видалити».

- Рядок зникає, лічильник «Знайдено: N» зменшується, з'являється банер «Замовлення … видалено».
- Сторінка не перезавантажується: адреса не змінюється, F5 не потрібен.
- «Скасувати» або Escape закривають діалог без видалення.

У терміналі Api: `DELETE /api/v1/orders/O-… - 204`, одразу за ним `GET /api/v1/orders?page=1&pageSize=10… - 200`.

У коді показати:

- `src/Web/Components/Shared/ConfirmDialog.razor` — діалог;
- `src/Web/Components/Pages/Orders.razor:119` — підключення діалогу, рядок 275 — `DeleteConfirmedAsync`, рядок 292 — `await LoadAsync()` (повторний запит до Api замість перезавантаження сторінки).

### Дод. 2. Пошук і сортування на боці Api (query-параметри)

Через Api. Від найбільшої суми:

```bash
curl -s "http://localhost:5080/api/v1/orders?sort=-total"
```

Пошук «миш» кирилицею, від найменшої суми:

```bash
curl -s "http://localhost:5080/api/v1/orders?sort=total&search=%D0%BC%D0%B8%D1%88"
```

Невідомий ключ сортування дає 400 з полем `Sort`:

```bash
curl -s "http://localhost:5080/api/v1/orders?sort=price"
```

У браузері: набрати «цем» у полі пошуку, потім клікнути заголовок «Сума» (▲, повторний клік — ▼) або вибрати варіант у списку «Сортування». У терміналі Api видно запити `…&search=…&sort=-total`, тобто фільтрує й сортує сервер, а не UI.

Що сортування йде в SQL: у терміналі Api (у Development SQL виводиться в журнал) з'явиться
`ORDER BY (SELECT COALESCE(SUM(CAST("o0"."UnitPrice" AS REAL) * …)) DESC, "o"."Id" … LIMIT`.

У коді показати:

- `src/Contracts/OrderQuery.cs` — `OrderSortKeys` (`createdAt`, `id`, `customer`, `total`, префікс `-`);
- `src/Api/Contracts/ListOrdersQuery.cs:21` — параметр `sort`, рядок 32 — `ParseSort`;
- `src/Api/Validation/ListOrdersQueryValidator.cs:25–28` — невідомий ключ → 400;
- `src/Core/Abstractions/OrderSort.cs` — тип сортування в Core;
- `src/Infrastructure/EfOrderStore.cs:38` — виклик, рядок 55 — `ApplySort`, рядки 64–66 — сортування за сумою;
- `src/Web/Services/OrderListQuery.cs` — UI лише складає рядок запиту;
- `src/Web/Components/Pages/Orders.razor:76` — клікабельний заголовок «Сума», рядок 192 — пошук.




## Лабораторна 13 — захист: Definition of Done і додаткові

Усі команди — з кореня репозиторію (гілка `lab13`). Api для `curl`:

```bash
dotnet run --project src/Api --urls http://localhost:5080
```

### 1. Core без посилань на EF Core та ASP.NET

```bash
dotnet list src/Core/Core.csproj reference
dotnet list src/Core/Core.csproj package
```

Показати: `src/Core/Core.csproj` — лише `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`.

### 2. Схема шарів у README актуальна

Показати: `README.md`, розділ «Архітектура» (рядок 8) — схема шарів, інверсія залежностей, команди міграцій.

```bash
dotnet list src/Infrastructure reference
dotnet list src/Api reference
dotnet list src/Web reference
dotnet list src/Cli reference
```

### 3. Єдиний формат помилок 400/404 на всіх ендпоінтах

```bash
curl -i -X POST http://localhost:5080/api/v1/orders -H "Content-Type: application/json" \
  -d '{"customer":"","lines":[{"productId":"","productName":"Цемент","unitPrice":185,"quantity":-1}]}'
curl -i http://localhost:5080/api/v1/orders/O-NOPE0000
dotnet test tests/Api.Tests --filter ErrorContractTests
```

Показати в коді:

- `src/Api/Program.cs:29` — `AddProblemDetails` (+ `instance`); `:79–80` — `UseExceptionHandler`, `UseStatusCodePages`;
- `src/Api/Endpoints/OrderEndpoints.cs:155` — `NotFoundProblem`, 404 для всіх маршрутів з `{id}`;
- `src/Api/Validation/ValidationFilter.cs:23` — 400 `ValidationProblem`;
- `src/Api/Errors/ExceptionHandlers.cs:51` — `DomainExceptionHandler` (400 / 409); `:90` — 500 без деталей.

### 4. .editorconfig у репозиторії, dotnet format --verify-no-changes проходить

```bash
dotnet format --verify-no-changes; echo $?
```

Показати: `.editorconfig` у корені поруч із `CrossApp.sln`.

### 5. Аналізатори увімкнені, збірка без попереджень

```bash
dotnet build -warnaserror
```

Показати: `Directory.Build.props` — рядок 14 (`AnalysisLevel` latest-recommended), 15 (`EnforceCodeStyleInBuild`),
20 (`TreatWarningsAsErrors`).

### 6. Мертвий код видалено або позначено [Obsolete] з причиною

```bash
git log --diff-filter=D --name-only --oneline lab12..lab13
git log --diff-filter=R --name-status --oneline lab12..lab13
```

Показати: `README.md`, таблиця «Що перенесено, видалено, перейменовано» (рядок 2045) — причини.

### 7. dotnet build + dotnet test OK після перенесення типів

```bash
dotnet restore && dotnet build -warnaserror && dotnet test
```

Очікувано: `0 Warning(s)`, 70 + 17 + 37 + 45 = 169 passed.

### 8. Коміт lab13, гілку злито

```bash
git branch --show-current
git log --oneline --graph -14
```

Видно малі коміти `refactor/lab13` і merge-коміт `--no-ff` у `lab13`.

### Додаткове 1. Directory.Build.props

```bash
dotnet build -warnaserror
```

Показати: `Directory.Build.props` — рядки 7–8 (`LangVersion`, `Nullable`), 20 (`TreatWarningsAsErrors`);
`src/Core/Core.csproj` — `Nullable`/`ImplicitUsings` там більше немає.

### Додаткове 2. Тест-«вартовий» архітектури

```bash
dotnet test --filter ArchitectureTests
```

Показати: `tests/Core.Tests/ArchitectureTests.cs` — рядок 40 (рефлексія `GetReferencedAssemblies`),
53 (перевірка `Core.csproj`), 66 (реалізація `IAsyncOrderStore` поза Core);
`tests/Infrastructure.Tests/ArchitectureTests.cs:15`, `tests/Web.Tests/ArchitectureTests.cs:18`.

Показати, що тест падає: дописати в `src/Core/Core.csproj` перед `</Project>`
`<ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore" Version="8.*" /></ItemGroup>`, потім:

```bash
dotnet test tests/Core.Tests --filter ArchitectureTests    # червоний
git checkout -- src/Core/Core.csproj                       # повернути
```

### Додаткове 3. Версіонування маршрутів /api/v1

```bash
curl -i http://localhost:5080/api/v1/orders    # 200
curl -i http://localhost:5080/api/orders       # 404
dotnet test tests/Api.Tests --filter UnversionedRoute
```

Показати: `src/Contracts/OrderQuery.cs:12` (маршрут) і `:29` (`ApiVersions`);
`src/Api/Endpoints/OrderEndpoints.cs:22` (Api бере той самий рядок, що й Web);
`README.md`, розділ «Версія контракту: /api/v1» (рядок 2097) — що буде з v1 після змін контракту.



11. Що ви видалили як мертвий код і чому це не зашкодило тестам?

Видалено:

SynchronizedOrderStore. Це адаптер IOrderStore → IAsyncOrderStore для Api 10-го тижня. З 11-го тижня Api працює через EfOrderStore, викликів адаптера в коді не було, лише згадка в коментарі.
Разом із ним видалено 3 тести, які перевіряли лише його. Тестувати неіснуючий код немає сенсу.
Решту тестів того файлу (сторінки, сортування, Revise) я залишив і перейменував клас на OrderPageQueryTests.
UniqueConstraintExceptionHandler в Api. Його обов'язок перейшов в Infrastructure (DuplicateOrderException). Тест «дубль номера → 409 без тексту SQLite» залишився і зелений: поведінка та сама, змінилося лише місце, де розпізнається помилка.
AppLog.Warn у Cli — жодного виклику.
Core/Dto/.gitkeep — тека не порожня, файл зайвий.
# ShopRAG

Навчальний інтернет-магазин з RAG-асистентом для консультацій за каталогом. Вітрина підтримує пошук, фільтри, порівняння однотипних товарів, кошик, оформлення замовлень та історію діалогів. Асистент добирає картки, перевіряє розпізнані вимоги й формує відповіді з посиланнями на товари.

## Код

| Де | Що містить |
| --- | --- |
| `web` | Вітрина й адмінпанель на React і TypeScript |
| `src/ShopRag.Api` | ASP.NET Core API, контракти HTTP, налаштування сервісів |
| `src/ShopRag.Domain` | Сутності та бізнес-правила |
| `src/ShopRag.Application` | Сценарії магазину, RAG, уточнення та перевірка рекомендацій |
| `src/ShopRag.Infrastructure` | EF Core, PostgreSQL, pgvector, Elasticsearch, ONNX і зовнішні адаптери |
| `tests` | Модульні й інтеграційні тести .NET |
| `tools` | Наповнення синтетичним каталогом, підготовка даних і засоби оцінювання |

## Локальний запуск

Потрібні .NET 8 SDK, Node.js 22 або новіший, Docker Compose та Ollama для генерації. Команди нижче для PowerShell. PostgreSQL з pgvector і Elasticsearch у Compose доступні лише з локальної машини. Для нового стенда використовуйте окремі томи Docker.

```powershell
docker compose up -d postgres elasticsearch
./tools/setup-semantic-model.ps1
ollama pull qwen3.5:9b-q4_K_M

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Port=5432;Database=shoprag;Username=shoprag;Password=shoprag_local_dev'
$env:AdminApiKey = [guid]::NewGuid().ToString('N')
$env:OrderEmail__Mode = 'Disabled'
dotnet run --project tools/ShopRag.SeedData
dotnet run --project src/ShopRag.Api
```

Скрипт векторної моделі завантажує фіксовані версії E5 і токенізатора та звіряє SHA-256. Комплект моделей завантажується окремо. Для входу в локальну адмінпанель використовуйте значення `AdminApiKey` із термінала API. Для окремої тестової копії БД задайте свій пароль у `SHOPRAG_DB_PASSWORD` перед запуском Compose і той самий пароль у рядку підключення.

В іншому терміналі запустіть вітрину.

```powershell
Set-Location web
npm ci
npm run dev
```

Типовий URL вітрини — `http://localhost:5173`, API — `http://localhost:5067`. Додаткова конфігурація вітрини описана у `web/.env.example`. Для лексичного та семантичного пошуку можна запустити переіндексацію після створення синтетичного каталогу. Функції доставки, пошти й Gemini потребують власних окремих налаштувань провайдерів. Зберігайте їх у змінних середовища або .NET User Secrets.

## Пошук, RAG і тестування

Лексичний пошук BM25 використовує Elasticsearch. Семантичний пошук перетворює текст на вектори E5 й ранжує картки за косинусною відстанню в PostgreSQL. Асистент може зводити видачі за RRF, застосовувати структуровані вимоги та відповідати за картками через серверні правила або мовну модель. Публічна копія містить програмний код дослідження. Для повторення конкретних замірів потрібні відповідні знімки каталогу, запити й еталони. Для запуску з нуля доступний синтетичний каталог.

```powershell
dotnet build ShopRag.sln
dotnet test ShopRag.sln
Set-Location web
npm run lint
npm test
npm run build
```

Інтеграційні тести використовують Docker для тестових екземплярів сховищ. Локальні документи КРМ, історія діалогів, журнали вимірювань, знімки товарних даних, вихідні фотографії та ключі інтеграцій зберігаються поза цією копією.

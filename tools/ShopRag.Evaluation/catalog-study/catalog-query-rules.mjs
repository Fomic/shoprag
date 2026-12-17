// Catalog criteria are written before running either search engine.
// Unqualified numeric conditions use the units of the named snapshot field.
const eq = (field, value) => ({ field, op: "eq", value });
const has = (field, value) => ({ field, op: "includes", value });
const ge = (field, value) => ({ field, op: "min", value });
const le = (field, value) => ({ field, op: "max", value });
const oneOf = (field, ...value) => ({ field, op: "oneOf", value });
const exists = field => ({ field, op: "exists" });
const exact = (query, sku, kind, model) => ({
  query, queryGroup: "exact", kind, must: [eq("@sku", sku)],
  ...(model ? { anchor: has("@name", model) } : {})
});
const specs = (query, must, prefer = []) => ({ query, queryGroup: "specs", must, prefer });
const intent = (query, must, rationale, prefer = [], weak = []) => ({
  query, queryGroup: "intent", must, prefer, weak, rationale
});
const absent = (query, kind, must, rationale) => ({ query, queryGroup: "unanswerable", kind, must, rationale });

const ram = "Оперативна пам’ять";
const diagonal = "Діагональ";
const display = "Роздільна здатність";
const hz = "Частота оновлення";
const screen = "Матриця";
const os = "Операційна система";
const disk = "Накопичувач";
const use = "Призначення";
const internal = "Вбудована пам’ять";
const battery = "Акумулятор";
const format = "Формат";
const connection = "Підключення";
const anc = "Активне шумозаглушення (ANC)";
const multi = "Підключення до двох пристроїв";
const hours = "Заявлена максимальна автономність";
const ports = "Порти";
const pd = "USB-C Power Delivery";
const wait = "Час відгуку GtG";
const capacity = "Місткість";
const bus = "Інтерфейс";
const vram = "Відеопам’ять";
const size = "Довжина";
const chip = "Графічний чип";
const weather = "Ступінь захисту";
const night = "Дальність нічного бачення";
const installation = "Встановлення";
const protocols = "Підтримувані протоколи";
const yes = field => eq(field, "Так");
const bus4 = has(bus, "PCIe 4.0");
const bus5 = has(bus, "PCIe 5.0");
const outdoor = has(installation, "На вулиці");
const poe = yes("Живлення PoE");
const front = yes("Двостороннє аудіо");
const weatherproof = oneOf(weather, "IP65", "IP66", "IP67", "IP68");
const fourK = eq(display, "3840 × 2160");
const overEar = eq(format, "Повнорозмірні");
const android = eq(os, "Android");
const apple = eq(os, "iOS");
const yes5g = yes("5G");
const pcie3 = has(bus, "PCIe 3.0");
const brand = value => eq("@brand", value);
const externalPrice = value => le("@price", value);

export const pilot = {
  "Ноутбук": [
    exact("Ноутбук HP Omen 16-ah0076TX", "REAL-LAP-0109BD28CB2E", "model", "16-ah0076TX"),
    intent("Ноутбук з Windows, щоб щодня носити на пари. Достатньо 8 гіг оперативки, але 16 краще.",
      [eq(os, "Windows"), le(diagonal, 14), ge(ram, 8)], "Переносність наближено оцінюємо діагоналлю до 14 дюймів.", [ge(ram, 16)])
  ],
  "Смартфон": [
    exact("REAL-PHN-02114192A60D", "REAL-PHN-02114192A60D", "sku"),
    specs("Смартфон 12 ГБ оперативної пам’яті, 256 ГБ вбудованої та NFC", [eq(ram, "12 ГБ"), eq(internal, "256 ГБ"), yes("NFC")])
  ],
  "Монітор": [
    specs("Монітор 27 дюймів з IPS та роздільною здатністю 2560×1440", [eq(diagonal, "27 ′′"), eq(screen, "IPS"), eq(display, "2560 × 1440")]),
    intent("Монітор для ноутбука. Хочу заряджатися від екрана через один кабель USB-C, потрібні хоча б 60 ват.",
      [ge(pd, 60)], "Дані про USB-C Power Delivery підтверджують потрібну потужність. Підтримку з боку ноутбука треба з’ясувати окремо.")
  ],
  "Навушники": [
    intent("Потрібні навушники для метро, щоб приглушували гул. Важливо, щоб повністю закривали вуха.",
      [overEar, yes(anc)], "Повнорозмірний формат і заявлене ANC. Вимірів ефективності шумозаглушення в транспорті немає."),
    absent("Навушники Sony MDR-7506 із каталогу", "absent_model", [has("@name", "MDR-7506")], "Модель перевіряємо за її кодом.")
  ],
  "SSD": [
    exact("Samsung 9100 PRO із радіатором, 2 ТБ", "REAL-SSD-0948AEEC9D51", "configuration", "Samsung 9100 PRO w/Heatsink"),
    specs("SSD PCIe 5.0 на 1 ТБ, M.2 2280", [bus5, ge(capacity, 1000), le(capacity, 1024), eq("Форм-фактор", "M.2-2280")])
  ],
  "Відеокарта": [
    specs("Відеокарта RTX 4070 Ti SUPER із 16 ГБ пам’яті", [eq(chip, "GeForce RTX 4070 Ti SUPER"), eq(vram, "16 ГБ")]),
    absent("Відеокарта з 64 ГБ відеопам’яті", "no_configuration", [eq(vram, "64 ГБ")], "Обсяг саме відеопам’яті.")
  ],
  "IP-камера": [
    intent("Хочу поставити камеру у дворі біля воріт. Потрібно бачити вночі хоча б на тридцять метрів і живити її мережевим кабелем.",
      [outdoor, poe, ge(night, 30)], "Каталог має підтвердити вуличне встановлення, PoE і дальність нічного бачення."),
    absent("Камера, яка записує 8K 7680×4320", "no_configuration", [eq(display, "7680 × 4320")], "Шукаємо саме вказану кількість пікселів.")
  ]
};

export const final = {
  "Ноутбук": [
    exact("Ноутбук Lenovo 83DV00XCIN", "REAL-LAP-0322457DC23C", "model", "83DV00XCIN"),
    exact("Артикул REAL-LAP-07524FA2A06A", "REAL-LAP-07524FA2A06A", "sku"),
    exact("Samsung Galaxy Book 5 360 np750qha-lg4in, 32 ГБ / 1 ТБ", "REAL-LAP-106E9AF871DC", "configuration", "np750qha-lg4in"),
    specs("Покажи ноутбуки Ryzen із 32 ГБ оперативної пам’яті та накопичувачем від 1 ТБ", [has("Процесор", "Ryzen"), eq(ram, "32 ГБ"), ge(disk, 1000)]),
    specs("Ноутбук Mac, 16 ГБ оперативної та екран 14 дюймів", [eq(os, "Mac"), eq(ram, "16 ГБ"), eq(diagonal, "14 ′′")]),
    specs("Ігровий ноутбук із відеокартою RTX 4060 та від 16 ГБ оперативної пам’яті", [eq(use, "Ігровий"), eq("Відеокарта", "NVIDIA RTX 4060"), ge(ram, 16)]),
    specs("Ноутбук Windows Intel Core i5, 16 ГБ RAM, екран Full HD", [eq(os, "Windows"), has("Процесор", "Intel Core i5"), eq(ram, "16 ГБ"), eq(display, "1920 × 1080")]),
    intent("Потрібна машина для виїзної роботи, щоб зручно носити. Накопичувач хоча б пів терабайта, хотілося б 16 гіг пам’яті.",
      [eq(use, "Тонкий і легкий"), ge(disk, 500)], "Переносність підтверджує позначка «Тонкий і легкий». 16 ГБ — перевага.", [ge(ram, 16)]),
    intent("Підбираю ноут для відеомонтажу. Хочу щонайменше 32 гіги оперативки й окрему відеокарту NVIDIA RTX.",
      [ge(ram, 32), has("Відеокарта", "NVIDIA RTX")], "Орієнтуємося на RAM і дискретну RTX. Варіант із RTX і 24 ГБ має оцінку 1 через брак RAM.",
      [], [ge(ram, 24), has("Відеокарта", "NVIDIA RTX")]),
    intent("Шукаю переносний комп’ютер від Apple для поїздок, з екраном не більшим за 13 дюймів.",
      [brand("Apple"), le(diagonal, 13)], "«Переносний комп’ютер» тут означає ноутбук. Габарит оцінюємо за діагоналлю."),
    intent("Хочу ноутбук для офісних задач. Потрібні Windows і 16 гіг RAM. Якщо влізе у 26 тисяч гривень, буде краще.",
      [eq(use, "Для роботи"), eq(os, "Windows"), ge(ram, 16)], "Призначення «Для роботи» фіксує офісний сценарій. Бюджет є побажанням за демоціною.",
      [externalPrice(26000)]),
    absent("Ноутбук із 128 ГБ оперативної пам’яті", "no_configuration", [eq(ram, "128 ГБ")], "Обсяг RAM, а не накопичувача."),
    absent("Дайте ноутбук з уже встановленою ChromeOS", "no_configuration", [eq(os, "ChromeOS")], "Фіксуємо ОС у картці, а не можливість інсталяції.")
  ],
  "Смартфон": [
    exact("Смартфон Samsung Galaxy F16 5G, 4 ГБ / 128 ГБ", "REAL-PHN-0C18F059D807", "configuration", "Galaxy F16 5G · 4 ГБ / 128 ГБ"),
    exact("Знайди REAL-PHN-0E8A2558E26C", "REAL-PHN-0E8A2558E26C", "sku"),
    exact("Vivo V70 FE 5G 12/256 ГБ", "REAL-PHN-052C66D3D559", "configuration", "V70 FE 5G"),
    specs("Смартфон Android з 5G, NFC і щонайменше 7000 мА·год", [android, yes5g, yes("NFC"), ge(battery, 7000)]),
    specs("Apple iOS на 256 ГБ вбудованої пам’яті та 8 ГБ оперативної", [apple, eq(internal, "256 ГБ"), eq(ram, "8 ГБ")]),
    specs("Смартфон з частотою 144 Гц і не менше 12 ГБ оперативної пам’яті", [eq(hz, "144 Гц"), ge(ram, 12)]),
    specs("Смартфон 512 ГБ з Android, основна камера від 108 Мп", [android, eq(internal, "512 ГБ"), ge("Основна камера", 108)]),
    intent("Треба мобілку для подорожі, щоб поміщалася в руці й можна було розрахуватися на касі без картки. До 6,3 дюйма.",
      [le(diagonal, 6.3), yes("NFC")], "Компактність задана діагоналлю. NFC — наближення для оплати, сумісність банку й гаманця залежить від користувача."),
    intent("Шукаю телефон для довгих поїздок без розетки. Візьму від 6500 мА·год, а від 7500 взагалі чудово.",
      [ge(battery, 6500)], "Порівнюємо паспортну місткість. Реальний час роботи не вимірювався.", [ge(battery, 7500)]),
    intent("Підкажи айфон, в який влізе багато знятих роликів. Згоден на 256 гіг, але пів терабайта кращий варіант.",
      [brand("Apple"), apple, ge(internal, 256)], "«Айфон» ототожнюємо з Apple+iOS. Пам’ять оцінюємо за розміром вбудованого накопичувача.", [ge(internal, 512)]),
    intent("Мобілку для ігор, щоб рухи в кадрі були плавні. Бажано 144 Гц, можна 120, пам’яті від 8 гіг.",
      [ge(hz, 120), ge(ram, 8)], "Частота екрана й оперативна пам’ять — проксі. Плавність конкретної гри не визначаємо.", [ge(hz, 144)]),
    absent("Покажи смартфон Nokia Lumia 1020", "absent_model", [has("@name", "Lumia 1020")], "Пошук конкретної моделі за назвою."),
    absent("Смартфон, який має 32 ГБ оперативної пам’яті", "no_configuration", [eq(ram, "32 ГБ")], "Шукаємо фізичну RAM, зазначену в каталозі.")
  ],
  "Монітор": [
    exact("Монітор Acer Nitro KG241Y Sbiip", "REAL-MON-109A0C805796", "model", "KG241Y Sbiip"),
    exact("Дисплей REAL-MON-372CB0BBD555", "REAL-MON-372CB0BBD555", "sku"),
    exact("ASUS ROG Swift PG32UCDP", "REAL-MON-701D3520E50B", "model", "PG32UCDP"),
    specs("Монітор 32 дюйми 3840×2160 з IPS Black", [fourK, eq(diagonal, "32 ′′"), eq(screen, "IPS Black")]),
    specs("Монітор QD-OLED 27 дюймів і частота від 360 Гц", [eq(diagonal, "27 ′′"), eq(screen, "QD-OLED"), ge(hz, 360)]),
    specs("Монітор VA 3440 на 1440, щонайменше 100 Гц", [eq(display, "3440 × 1440"), eq(screen, "VA"), ge(hz, 100)]),
    specs("Монітор із HDMI 2.1 та DisplayPort 1.4", [has(ports, "HDMI 2.1"), has(ports, "DP 1.4")]),
    intent("Хочу один широкий екран, щоб помістити дві програми поруч. Орієнтуюся на формат 21:9 і понад 30 дюймів.",
      [ge(diagonal, 31), oneOf(display, "3440 × 1440", "5120 × 2160")], "Каталожні 3440×1440 і 5120×2160 відповідають класу ultrawide 21:9."),
    intent("Треба екран для консолі в 4К. Потрібен порт HDMI 2.1, екран має працювати від 120 Гц.",
      [fourK, has(ports, "HDMI 2.1"), ge(hz, 120)], "Оцінюємо окремо роздільну здатність монітора, його частоту і порт. Наскрізна підтримка 4K/120 конкретною консоллю поза цим тестом."),
    intent("Для кіберспортсмена потрібен екран із малою затримкою переходів, до 1 мс GtG. Від 240 Гц, за рівних умов краще 360.",
      [ge(hz, 240), le(wait, 1)], "Рахуємо паспортні GtG та частоту. Моделі від 240 Гц із непідтвердженим або гіршим GtG мають оцінку 1.", [ge(hz, 360)], [ge(hz, 240)]),
    intent("Мені треба екран, який через Type-C підживить робочий ноут на 65 Вт. Добре, якщо ще є HDMI.",
      [ge(pd, 65)], "Збіг визначаємо за заявленою потужністю USB-C PD. HDMI — перевага.", [has(ports, "HDMI")]),
    absent("Монітор Dell UltraSharp U2412M", "absent_model", [has("@name", "U2412M")], "Конкретний код моделі."),
    absent("Дисплей із частотою 720 Гц", "no_configuration", [eq(hz, "720 Гц")], "Частота оновлення має бути заявлена в каталозі.")
  ],
  "Навушники": [
    exact("Навушники Campfire Audio Iris", "REAL-AUD-10799FF455B5", "model", "Campfire Audio Iris"),
    exact("Навушники REAL-AUD-29333B3E2F0D", "REAL-AUD-29333B3E2F0D", "sku"),
    exact("Sony INZONE H9 II", "REAL-AUD-6ED0D5615684", "model", "INZONE H9 II"),
    specs("TWS з активним шумозаглушенням і кодеком LDAC", [eq(format, "TWS"), yes(anc), has("Кодеки", "LDAC")]),
    specs("Навушники 32 Ом, дротове підключення та мікрофон", [eq("Імпеданс", "32 Ом"), has(connection, "Дротове"), yes("Мікрофон")]),
    specs("Повнорозмірні Bluetooth-навушники з 60 годинами автономності", [overEar, has(connection, "Bluetooth"), eq(hours, "60 год")]),
    specs("TWS з IP57 і мікрофоном", [eq(format, "TWS"), eq(weather, "IP57"), yes("Мікрофон")]),
    intent("Потрібна гарнітура, щоб залишатися під’єднаним до ноутбука й телефону одночасно і мати мікрофон.",
      [yes(multi), yes("Мікрофон")], "Перевіряємо прямо зазначене підключення до двох пристроїв і мікрофон."),
    intent("Шукаю навушники для бігу, маленькі, щоб не заважали дроти. Хочу маркування від бризок IPX4 або IP54.",
      [eq(format, "TWS"), oneOf(weather, "IPX4", "IP54")],
      "Компактні бездротові моделі — TWS. У запиті задано два допустимі маркування."),
    intent("Треба навушники у літак на довгий рейс. Щоб давили шум, повністю охоплювали вуха й працювали від 30 годин.",
      [overEar, yes(anc), ge(hours, 30)], "ANC, повнорозмірний формат і паспортна максимальна автономність. Роботу з увімкненим ANC окремо не підтверджуємо."),
    intent("Гарнітура до ПК для гри й голосового чату, щоб без кабелю. Потрібен свій USB-адаптер, а Bluetooth буде плюсом.",
      [has(connection, "Радіоадаптер 2,4 ГГц"), yes("Мікрофон")], "Каталог позначає власне радіопідключення 2,4 ГГц. Формат адаптера потрібно звірити за виробником.", [has(connection, "Bluetooth")]),
    absent("Покажи дротові навушники Koss Porta Pro Classic", "absent_model", [has("@name", "Porta Pro")], "У каталозі перевіряємо всю названу серію."),
    absent("Покажи час затримки в Bluetooth-режимі для Sony INZONE H9 II", "missing_field",
      [has("@name", "INZONE H9 II"), exists("Затримка Bluetooth")], "Модель є, узгодженого виміру затримки в атрибутах або описі немає.")
  ],
  "SSD": [
    exact("SSD Lexar EQ790 1 ТБ", "REAL-SSD-0E6653403895", "configuration", "Lexar EQ790"),
    exact("Накопичувач REAL-SSD-067336A49C2E", "REAL-SSD-067336A49C2E", "sku"),
    exact("Seagate FireCuda 540 на 1 ТБ", "REAL-SSD-0C3FB16F4052", "configuration", "Seagate FireCuda 540"),
    specs("SSD M.2 2280 PCIe 4.0 x4 2 ТБ", [eq("Форм-фактор", "M.2-2280"), eq(bus, "M.2 PCIe 4.0 X4"), ge(capacity, 2000), le(capacity, 2048)]),
    specs("SSD Seagate 4 ТБ, PCIe 4.0", [brand("Seagate"), eq(capacity, "4000 ГБ"), bus4]),
    specs("Накопичувач WD M.2 PCIe 3.0, 500 або 512 ГБ", [oneOf("@brand", "Western Digital", "WD"), pcie3, oneOf(capacity, "500 ГБ", "512 ГБ")]),
    specs("SSD M.2 SATA на 500–512 ГБ", [eq(bus, "M.2 SATA"), ge(capacity, 500), le(capacity, 512)]),
    intent("Потрібен другий диск під важкі ігри. На платі є M.2 PCIe четвертого покоління. Хочу хоча б два терабайти.",
      [bus4, ge(capacity, 2000)], "Добираємо серед моделей PCIe 4.0 із місткістю ≥2 ТБ. Інші покоління тут поза критерієм."),
    intent("Шукаю диск, щоб оживити старий ноутбук. Його слот M.2 приймає тільки SATA, мені достатньо хоча б 240 гіг.",
      [eq(bus, "M.2 SATA"), ge(capacity, 240)], "SATA — сувора умова сумісності. Місткість бере початок від заданого порога."),
    intent("Потрібен твердотільний накопичувач до робочої станції на 2 ТБ, місця для окремого радіатора нема, хочу із заводським.",
      [ge(capacity, 2000), le(capacity, 2048), has("@name", "heatsink")], "Каталог явно зазначає heatsink у назві конфігурації."),
    intent("Підбираю накопичувач у слот NVMe третього покоління для резервної копії, бажано два терабайти, але вистачить одного.",
      [pcie3, ge(capacity, 1000)], "Фіксуємо PCIe 3.0 як каталогове позначення цільової групи. ≥2 ТБ — перевага.", [ge(capacity, 2000)]),
    absent("Мені потрібен твердотільний диск SATA 2,5 дюйма на 1 ТБ", "no_configuration",
      [has("Форм-фактор", "2.5"), has(bus, "SATA"), ge(capacity, 1000), le(capacity, 1024)], "Запит на 2,5-дюймовий пристрій. Знімок містить лише форм-фактор M.2-2280."),
    absent("Який ресурс запису в TBW у Lexar EQ790 1 ТБ?", "missing_field",
      [has("@name", "Lexar EQ790"), eq(capacity, "1000 ГБ"), exists("Ресурс запису TBW")], "У знімку є модель, але TBW відсутній в атрибутах і в описі.")
  ],
  "Відеокарта": [
    exact("PowerColor Hellhound Radeon RX 7900 XT 20 ГБ", "REAL-GPU-0030EF8093B4", "configuration", "PowerColor Hellhound Radeon RX 7900 XT"),
    exact("Відеокарта REAL-GPU-07ECE6820356", "REAL-GPU-07ECE6820356", "sku"),
    exact("Inno3D Twin X2 OC RTX 5050 8 ГБ", "REAL-GPU-17A4A9DFF98E", "configuration", "Inno3D Twin X2 OC GeForce RTX 5050"),
    specs("Відеокарта Radeon RX 7800 XT з 16 ГБ і довжиною до 330 мм", [eq(chip, "Radeon RX 7800 XT"), eq(vram, "16 ГБ"), le(size, 330)]),
    specs("Відеокарта RTX 5080 довжиною до 330 мм і пам’яттю 16 ГБ", [eq(chip, "GeForce RTX 5080"), eq(vram, "16 ГБ"), le(size, 330)]),
    specs("Відеокарта Intel Arc B580 12 ГБ", [eq(chip, "Arc B580"), eq(vram, "12 ГБ")]),
    specs("Відеокарта GeForce з 24 ГБ пам’яті та максимальна частота GPU від 2500 МГц", [has(chip, "GeForce"), eq(vram, "24 ГБ"), ge("Максимальна частота GPU", 2500)]),
    intent("Збираю малий корпус. Треба відеокарту NVIDIA, щоб влізла в 280 мм і мала хоча б 8 гіг відеопам’яті.",
      [has(chip, "GeForce"), le(size, 280), ge(vram, 8)], "Умови беруться з чипа, довжини та VRAM. Прилягання кабелів і товщина потребують окремої перевірки."),
    intent("Хочу карту для великих текстур. Розглядаю Radeon від 16 гіг власної пам’яті, 20 і більше було б краще.",
      [has(chip, "Radeon"), ge(vram, 16)], "Відеопам’ять є заданим критерієм, швидкість ігор не прогнозуємо.", [ge(vram, 20)]),
    intent("Шукаю відеокарту для локальних моделей. Обов’язково GeForce з мінімум 16 гігами, якщо можна — від 24 гігів.",
      [has(chip, "GeForce"), ge(vram, 16)], "Орієнтуємося лише на заявлений обсяг VRAM та сімейство, без тверджень про сумісність моделі.", [ge(vram, 24)]),
    intent("Підбираю компактну карту Intel для невеликого корпуса. Потрібно до 300 мм, менше 270 мм було б зручніше.",
      [has(chip, "Arc"), le(size, 300)], "Довжина в міліметрах і сімейство Intel Arc.", [le(size, 269)]),
    absent("Ігрова відеокарта AMD Radeon VII", "absent_model", [eq(chip, "Radeon VII")], "Конкретний графічний чип."),
    absent("Відеокарта з 48 ГБ власної відеопам’яті", "no_configuration", [eq(vram, "48 ГБ")], "Розмір VRAM у каталозі.")
  ],
  "IP-камера": [
    exact("Камера Dahua IPC-HFW5859E1-Z4E-IL-ATC-LE", "REAL-CAM-0062EC671396", "model", "IPC-HFW5859E1-Z4E-IL-ATC-LE"),
    exact("IP-камера REAL-CAM-0122824ADFD2", "REAL-CAM-0122824ADFD2", "sku"),
    exact("Reolink Argus 4 Pro, камера", "REAL-CAM-0394DCF28FF6", "model", "Reolink Argus 4 Pro"),
    specs("IP-камера 3840×2160, PoE, IP67", [fourK, poe, eq(weather, "IP67")]),
    specs("Купольна IP-камера з ONVIF та роздільною здатністю 2560×1440", [eq("Корпус", "Купольна"), has(protocols, "ONVIF"), eq(display, "2560 × 1440")]),
    specs("IP-камера Wi-Fi, підтримка microSD від 512 ГБ", [has(connection, "Wi-Fi"), ge("Карта пам’яті microSD", 512)]),
    specs("Поворотна IP-камера PTZ із RTSP, нічне бачення від 30 м", [eq("Корпус", "Поворотна PTZ"), has(protocols, "RTSP"), ge(night, 30)]),
    intent("Потрібна камера до хвіртки, щоб чути гостя та говорити з ним. Стоятиме надворі під дощем.",
      [outdoor, front, weatherproof], "Двостороннє аудіо, вуличне встановлення й IP65–IP68 як критерії сценарію."),
    intent("Камеру хочу додати до свого відеореєстратора через ONVIF. До точки йде тільки мережевий кабель, розетки немає.",
      [has(protocols, "ONVIF"), poe], "Реєстратор використовує ONVIF, відсутність живлення на точці означає PoE за наявного джерела."),
    intent("Потрібна камера в кімнату, уміє без мережевого кабелю і можна поговорити через неї. Запис на карту буде плюсом.",
      [has(installation, "У приміщенні"), has(connection, "Wi-Fi"), front], "Вибираємо за трьома підтвердженими ознаками. Атрибут microSD підтверджує запис на карту.", [exists("Карта пам’яті microSD")]),
    intent("Хочу рухати погляд камери віддалено по подвір’ю, у темряві потрібні хоча б 20 метрів, краще 40.",
      [eq("Корпус", "Поворотна PTZ"), outdoor, ge(night, 20)], "Керований поворот у каталозі описаний як PTZ. Нічна дальність ≥40 м — побажання.", [ge(night, 40)]),
    absent("IP-камера Axis P3245-LVE", "absent_model", [has("@name", "P3245-LVE")], "Перевіряємо код моделі незалежно від бренду."),
    absent("IP-камера під карту microSD на 2 ТБ", "no_configuration", [ge("Карта пам’яті microSD", 2000)], "Потрібна підтверджена підтримка карти такого обсягу.")
  ]
};

export const warmup = [
  "Лептоп MSI Thin A15 B7UC-610IN",
  "Чи є Poco C75 5G 4/128?",
  "Монітор LG 27GS95QE-B",
  "Акустична гарнітура Soundcore Space One",
  "Накопичувач Lexar NM710 500 ГБ",
  "Відеокарта GeForce RTX 4070 від NVIDIA Founders Edition",
  "Камера Annke C500 I51HL",
  "Знайди екран для столу з діагоналлю до 25 дюймів"
];

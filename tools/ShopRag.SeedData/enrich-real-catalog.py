"""Enrich the frozen ShopRAG catalog from pinned, local source exports."""
import argparse
import csv
import hashlib
import json
import re
import unicodedata
from collections import Counter, defaultdict
from pathlib import Path

VERSION = "shoprag-real-1000-20261208-v2"
BASE_NAME = "shoprag-real-1000-20261206.json"
DISPLAY = "Матриця"
REFRESH = "Частота оновлення"
DIAGONAL = "Діагональ"
RESOLUTION = "Роздільна здатність"
MEMORY = "Оперативна пам’ять"
BASE_DIR = Path(__file__).resolve().parent / "data"

APPLE_PHONES = {
    "appleiphone15": ("111831", 60, 171, "https://www.dxomark.com/apple-iphone-15-display-test/"),
    "appleiphone15plus": ("111830", 60, 201, "https://www.dxomark.com/apple-iphone-15-plus-display-test/"),
    "appleiphone16plus": ("121030", 60, 199, "https://www.notebookcheck.net/Apple-iPhone-16-Plus-smartphone-review-The-big-one-with-a-new-design-and-lots-of-buttons.895629.0.html"),
    "appleiphone16promax": ("121032", 120, 227, None),
    "appleiphone16e": ("122208", 60, 167, "https://www.notebookcheck.net/Apple-s-new-budget-wonder-weapon-against-the-competition-Apple-iPhone-16e-review.1009234.0.html"),
    "appleiphone17": ("https://www.apple.com/iphone-17/specs/", 120, 177, None),
    "appleiphone17pro": ("125090", 120, 206, None),
    "appleiphone17promax": ("https://support.apple.com/en-ie/125091", 120, 233, None),
    "appleiphoneair": ("https://www.apple.com/iphone-air/specs/", 120, 165, None),
    "appleiphone17e": ("126470", 60, 169, "https://www.gsmarena.com/apple_iphone_17e-review-2945p3.php"),
}
APPLE_AIR = {
    ("m3", (1664, 2560)): ("https://support.apple.com/en-us/118551", 13.6, 52.6,
                          "https://www.tomshardware.com/laptops/ultrabooks-ultraportables/apple-macbook-air-m3-review-13-15-2024"),
    ("m4", (1664, 2560)): ("https://support.apple.com/en-la/122209", 13.6, 53.8,
                          "https://www.notebookcheck.net/The-passively-cooled-M4-SoC-makes-the-competition-look-old-Apple-MacBook-Air-13-M4-base-model-review.1002534.0.html"),
    ("m4", (1864, 2880)): ("https://support.apple.com/en-ie/122210", 15.3, 66.5,
                          "https://www.tomshardware.com/laptops/macbooks/macbook-air-m4-2025-review"),
}
APPLE_PRO = {
    ("m4", (1964, 3024)): ("https://support.apple.com/en-mide/121552", 14.2),
    ("m4", (2234, 3456)): ("https://support.apple.com/en-la/121554", 16.2),
    ("m5", (1964, 3024)): ("https://support.apple.com/en-ie/125405", 14.2),
}
APPLE_PRO_PANEL = "https://www.apple.com/macbook-pro/compare/?modelList=MacBook-Pro-14-M5%2CMacBook-Pro-14-M4%2CMacBook-Pro-14-M4-Pro"
APPLE_PRO_16_PANEL = "https://www.digitaltrends.com/computing/apple-macbook-pro-m4-review/"

def tidy(value):
    return " ".join(unicodedata.normalize("NFKC", str(value or "")).split())

def identity(value):
    return "".join(char for char in tidy(value).casefold() if char.isalnum())

def title_key(value):
    return identity(re.sub(r"\([^()]*\)|\blaptop\b", " ", tidy(value), flags=re.I))

def printed_number(number, unit):
    return f"{number:g}".replace(".", ",") + " " + unit if number is not None else None

def capture(value, pattern):
    match = re.search(pattern, tidy(value), re.I)
    return match.group(1) if match else None

def quantity(value, unit_pattern):
    number = capture(value, rf"(?<![\d.])(\d+(?:\.\d+)?)\s*(?:{unit_pattern})(?![a-z])")
    return float(number) if number else None

def positive(value, low, high):
    try:
        number = float(tidy(value))
        return number if low <= number <= high else None
    except ValueError:
        return None

def pixels(value):
    match = re.search(r"(\d{3,4})\s*[x×]\s*(\d{3,4})", tidy(value), re.I)
    return tuple(sorted(map(int, match.groups()))) if match else None

def data_capacity(value):
    match = re.search(r"(\d+(?:\.\d+)?)\s*(TB|GB)\b", tidy(value), re.I)
    if not match:
        return None
    amount, unit = match.groups()
    return int(float(amount) * (1024 if unit.upper() == "TB" else 1))

def tech_name(value):
    text = tidy(value)
    patterns = (
        (r"\b(?:dynamic\s+)?amoled\b", "AMOLED"),
        (r"\bp[\s-]?oled\b", "P-OLED"),
        (r"\boled\b", "OLED"),
        (r"\bips\s*[- ]\s*(?:level|like)\b", "IPS-рівня"),
        (r"\bips\b", "IPS"),
        (r"\bpls\b", "PLS"),
        (r"\btn\b", "TN"),
        (r"\bva\b", "VA"),
        (r"\b(?:tft\s+lcd|lcd)\b", "LCD"),
    )
    return next((label for pattern, label in patterns if re.search(pattern, text, re.I)), None)

def hz(value):
    number = quantity(value, "Hz")
    return printed_number(number, "Гц") if number and 24 <= number <= 600 else None

def ip(value):
    match = re.fullmatch(r"IP(?:[0-6X][0-9X])(?:\s*/\s*IP[0-6X][0-9X])?", tidy(value), re.I)
    return re.sub(r"\s+", "", match.group().upper()) if match else None

def yesno(value):
    word = tidy(value).split(",", 1)[0].casefold()
    return {"true": "Так", "false": "Ні", "yes": "Так", "no": "Ні"}.get(word)

def weight(value, laptop=False):
    grams = quantity(value, "g")
    if grams is None:
        kg = quantity(value, "kg")
        grams = kg * 1000 if kg is not None else None
    if grams is not None and (500 <= grams <= 7000 if laptop else 70 <= grams <= 450):
        return printed_number(grams / 1000 if laptop else grams, "кг" if laptop else "г")
    return None

def ram_type(value):
    match = capture(value, r"\b((?:LP)?DDR[345](?:X|L)?|GDDR[567]X?)\b")
    return match.upper() if match else None

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def csv_rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))

def unique_by(items, fn):
    output = defaultdict(list)
    for item in items:
        output[fn(item)].append(item)
    return output

def take_agreed(candidates, select):
    values = {value for item in candidates if (value := select(item)) is not None}
    return values.pop() if len(values) == 1 else None

def first(row, *fields):
    return next((row[key] for key in fields if row.get(key)), "")

def laptop_origin(cleaned, raw_candidates):
    target_ram = int(cleaned["ram_gb"])
    target_disk = int(cleaned["storage_gb"])
    target_pixels = tuple(sorted((int(cleaned["display_width_px"]), int(cleaned["display_height_px"]))))
    chip = identity(cleaned["cpu_model"])
    same = [row for row in raw_candidates if data_capacity(row["ram"]) == target_ram
            and data_capacity(row["storage"]) == target_disk and pixels(row["display"]) == target_pixels
            and chip in identity(row["processor"])]
    priced = [row for row in same if re.sub(r"\D", "", row["price"]) == cleaned["price"]
              and row["rating"] == cleaned["rating"]]
    return priced or same

def laptop_detail_matches(cleaned, original, candidates):
    exact_titles = {identity(row["model"]) for row in original}
    target_ram = int(cleaned["ram_gb"])
    target_disk = int(cleaned["storage_gb"])
    target_resolution = tuple(sorted((int(cleaned["display_width_px"]), int(cleaned["display_height_px"]))))
    chip = identity(cleaned["cpu_model"])
    matches = []
    for row in candidates:
        ram = data_capacity(first(row, "Memory.RAM", "Memory.System Memory", "General.RAM", "Processor And Memory Features.RAM"))
        disk = data_capacity(first(row, "Memory.Solid State Drive", "Storage.SSD Capacity", "Memory.Hard Disk Capacity",
                                   "Memory.eMMC Storage", "General.Storage Capacity", "Storage.HDD Capacity"))
        resolution = pixels(first(row, "Display.Resolution", "Display And Audio Features.Screen Resolution",
                                  "Display Details.Display Resolution", "General.Display Resolution", "General.Screen Resolution"))
        cpu = identity(first(row, "Processor.Model", "Processor.Processor", "Technical Details.Processor Type", "Processor And Memory Features.Processor Variant"))
        if (ram is not None and ram != target_ram or disk is not None and disk != target_disk
                or resolution is not None and resolution != target_resolution or cpu and chip not in cpu and chip not in identity(row["Name"])):
            continue
        if identity(row["Name"]) in exact_titles or (ram, disk, resolution) == (target_ram, target_disk, target_resolution) and (chip in cpu or chip in identity(row["Name"])):
            matches.append(row)
    exact = [row for row in matches if identity(row["Name"]) in exact_titles]
    return exact or matches

def enrich_laptop(product, cleaned, raw_laptops, detail_laptops, labels):
    key = title_key(cleaned["model"])
    original = laptop_origin(cleaned, raw_laptops.get(key, []))
    candidates = laptop_detail_matches(cleaned, original, detail_laptops.get(key, []))
    cores = positive(cleaned["cpu_core_count"], 1, 96)
    threads = positive(cleaned["cpu_thread_count"], 1, 192)
    values = {
        "Ядра процесора": f"{cores:g}" if cores is not None else None,
        "Потоки процесора": f"{threads:g}" if threads is not None else None,
        "Тип графіки": {"integrated": "Інтегрована", "dedicated": "Дискретна"}.get(cleaned["gpu_type"].casefold()),
    }
    add_attributes(product, values, labels["laptop_base"], cleaned["model"])
    if original:
        original_name = " | ".join(dict.fromkeys(row["model"] for row in original))
        add_attributes(product, {
            DIAGONAL: take_agreed(original, lambda r: printed_number(quantity(r["display"], "inches"), "′′")),
            "Тип оперативної пам’яті": take_agreed(original, lambda r: ram_type(r["ram"])),
            "Тип накопичувача": take_agreed(original, lambda r: (capture(r["storage"], r"\b(SSD|HDD|eMMC)\b") or "").replace("emmc", "eMMC") or None),
            DISPLAY: take_agreed(original, lambda r: tech_name(r["display"])),
        }, labels["laptop_raw"], original_name)

    if not candidates:
        return
    name = " | ".join(dict.fromkeys(row["Name"] for row in candidates))
    spec = lambda *fields: take_agreed(candidates, lambda r: tidy(first(r, *fields)) or None)
    from_fields = lambda fn, *fields: take_agreed(candidates, lambda r: fn(first(r, *fields)))
    ports = spec("Connectivity.USB Ports", "Port And Slot Features.USB Port")
    add_attributes(product, {
        DISPLAY: from_fields(tech_name, "Display.Type", "Display.Screen Type", "Display And Audio Features.Screen Type", "Display Details.Display Type")
            or from_fields(tech_name, "Display.Features", "Display Details.Display Features"),
        REFRESH: from_fields(hz, "Display.Refresh Rate", "Display And Audio Features.Refresh Rate") or
            from_fields(lambda s: hz(capture(s, r"(\d+\s*Hz)\s+(?:screen )?refresh rate") or ""), "Display.Features"),
        "Сенсорний екран": from_fields(yesno, "Display.Touch", "Display And Audio Features.Touchscreen", "Display Details.Display Touchscreen"),
        "Тип оперативної пам’яті": from_fields(ram_type, "Memory.RAM Type", "Memory.RAM", "Processor And Memory Features.RAM Type"),
        "Інтерфейс накопичувача": from_fields(lambda s: tidy(s) if re.fullmatch(r"(?:NVMe|PCIe|SATA)(?:[\w. /-]{0,30})", tidy(s), re.I) else None,
                                            "Memory.SSD Interface", "Technical Details.Hard Drive Interface"),
        "Ємність акумулятора": from_fields(lambda s: printed_number(quantity(s, r"Wh|WHrs"), "Вт·год"), "Battery.Battery", "Battery.Battery Details",
                                          "Technical Details.Lithium Battery Energy Content"),
        "Вага": from_fields(lambda s: weight(s, laptop=True), "General.Weight", "Dimensions.Weight", "General Information.Weight"),
        "USB-порти": ports if ports and len(ports) < 100 and re.search(r"\bUSB\b", ports, re.I) else None,
        "HDMI": spec("Connectivity.HDMI", "Port And Slot Features.HDMI Port") if spec("Connectivity.HDMI", "Port And Slot Features.HDMI Port") in ("HDMI 2.0", "HDMI 2.1") else
            from_fields(yesno, "Connectivity.HDMI", "Port And Slot Features.HDMI Port"),
        "Wi-Fi": from_fields(lambda s: "Wi-Fi " + code if (code := capture(s, r"\bWi-Fi\s*(6E|[4-7])\b")) else None, "Connectivity.WiFi"),
    }, labels["laptop_detail"], name)

def enrich_phone(product, original, detail_phones, labels):
    lead = product["name"].rsplit(" · ", 1)[0]
    model_key = title_key(lead)
    named = detail_phones.get(model_key, [])
    ram, storage = int(float(original["ram_capacity"])), int(float(original["internal_memory"]))
    resolution = tuple(sorted((int(original["display_resolution_width_px"]), int(original["display_resolution_height_px"]))))
    chip = re.sub(r"^(apple|bionic|mediatek|qualcomm|samsung|unisoc)+", "", identity(original["processor_model"]))
    candidates = [row for row in named
                  if data_capacity(row.get("Memory.RAM")) == ram and data_capacity(row.get("Memory.Storage")) == storage
                  and pixels(row.get("Display.Size")) == resolution
                  and (not chip or not row.get("Technical.Chipset") or chip in identity(row["Technical.Chipset"]))]
    details_name = " | ".join(dict.fromkeys(row["Name"] for row in candidates))
    main = {
        "Швидка дротова зарядка": printed_number(positive(original["fast_charging_watt"], 1, 250), "Вт"),
        "Фронтальна камера": printed_number(positive(original["front_camera_primary"], 1, 200), "Мп"),
        "Підтримка карти пам’яті": yesno(original["memory_card_supported"]),
        "Макс. обсяг карти пам’яті": printed_number(positive(original["memory_card_max_gb"], 16, 4096), "ГБ"),
        "ІЧ-порт": yesno(original["has_ir_blaster"]),
    }
    add_attributes(product, main, labels["phone_base"], original["index"])
    if candidates:
        from_fields = lambda fn, *fields: take_agreed(candidates, lambda r: fn(first(r, *fields)))
        add_attributes(product, {
            DISPLAY: from_fields(tech_name, "Display.Type"),
            REFRESH: from_fields(hz, "Display.Size"),
            "Ступінь захисту": from_fields(ip, "Extra.IP Rating"),
            "Вага": from_fields(weight, "Design.Weight"),
            "Тип оперативної пам’яті": from_fields(ram_type, "Memory.RAM Type"),
            "Тип вбудованої пам’яті": from_fields(lambda s: tidy(s) if re.fullmatch(r"(?:UFS|eMMC|NVMe)(?: [1-5]\.\d)?", tidy(s), re.I) else None, "Memory.Storage Type"),
            "Бездротова зарядка": from_fields(lambda s: printed_number(quantity(s, "W"), "Вт") or yesno(s), "Battery.Wireless Charging"),
            "eSIM": from_fields(yesno, "General.eSIM Support"),
        }, labels["phone_detail"], details_name, update_existing=False)
    if not candidates:
        # The screen can be shared by different memory sizes of the same model.
        display_variants = [row for row in named if chip and chip in identity(row.get("Technical.Chipset"))
                            and pixels(row.get("Display.Size")) == resolution]
        display_names = " | ".join(dict.fromkeys(row["Name"] for row in display_variants))
        add_attributes(product, {
            DISPLAY: take_agreed(display_variants, lambda r: tech_name(r.get("Display.Type"))),
            REFRESH: take_agreed(display_variants, lambda r: hz(r.get("Display.Size"))),
        }, labels["phone_detail"], display_names, update_existing=False)
    apple = APPLE_PHONES.get(identity(lead))
    if apple:
        spec, refresh, grams, refreshing = apple
        url = spec if spec.startswith("https:") else f"https://support.apple.com/en-us/{spec}"
        add_attributes(product, {DISPLAY: "OLED", "Вага": printed_number(grams, "г"), "Ступінь захисту": "IP68",
                                 "Назва дисплея": "Super Retina XDR"}, url, lead)
        add_attributes(product, {REFRESH: printed_number(refresh, "Гц")}, refreshing or url, lead)
        if refresh == 120:
            add_attributes(product, {"Адаптивна частота оновлення": "Так"}, url, lead)

def enrich_apple_laptop(product, original):
    if product["brand"] != "Apple":
        return
    chip = original["cpu_series"].strip().casefold()
    display_pixels = pixels(product["attributes"][RESOLUTION])
    series = title_key(original["model"])
    if "macbookair" in series and (details := APPLE_AIR.get((chip, display_pixels))):
        url, diagonal, battery, refresh_source = details
        add_attributes(product, {DISPLAY: "IPS", DIAGONAL: printed_number(diagonal, "′′"), "Назва дисплея": "Liquid Retina",
                                 "Ємність акумулятора": printed_number(battery, "Вт·год")}, url, original["model"])
        add_attributes(product, {REFRESH: "60 Гц"}, refresh_source, original["model"])
    elif "macbookpro" in series and (details := APPLE_PRO.get((chip, display_pixels))):
        url, diagonal = details
        add_attributes(product, {DIAGONAL: printed_number(diagonal, "′′"), REFRESH: "120 Гц",
                                 "Адаптивна частота оновлення": "Так", "Назва дисплея": "Liquid Retina XDR"}, url, original["model"])
        panel_source = APPLE_PRO_16_PANEL if diagonal == 16.2 else APPLE_PRO_PANEL
        add_attributes(product, {DISPLAY: "LCD (Mini-LED)"}, panel_source, original["model"])

def add_attributes(product, values, source, record, update_existing=True):
    for key, value in values.items():
        if not value or len(value) > 500:
            continue
        current = product["attributes"].get(key)
        if current is not None and (current == value or not update_existing):
            continue
        product["attributes"][key] = value
        product.setdefault("attributeEvidence", {})[key] = {"source": source, "record": record}


def percent(value):
    return printed_number(quantity(value, "%"), "%")

def monitor_fields(row):
    brightness = tidy(row.get("peak_brightness"))
    curve = tidy(row.get("curvature"))
    return {
        "Пікова яскравість": re.sub(r"\bnits?\b", "кд/м²", brightness, flags=re.I) if brightness and re.search(r"\d", brightness) else None,
        "Охоплення sRGB": percent(row.get("srgb")),
        "Охоплення DCI-P3": percent(row.get("dci_p3")),
        "Адаптивна синхронізація": tidy(row.get("adaptive_sync")) if tidy(row.get("adaptive_sync")).casefold() not in ("n/a", "none", "no") else None,
        "Форма екрана": "Плоский" if curve.casefold() == "flat" else "Вигнутий" if re.search(r"\d{3,4}\s*R\b", curve, re.I) else None,
        "Радіус кривизни": curve.upper() if re.fullmatch(r"\d{3,4}R", curve, re.I) else None,
    }

def headphone_fields(row):
    drivers = {"dynamic": "Динамічний", "planar": "Планарний", "balanced-armature": "Арматурний",
               "hybrid": "Гібридний", "electrostatic": "Електростатичний"}
    fit = {"closed": "Закрите", "open": "Відкрите", "semi-open": "Напіввідкрите",
           "closed-back": "Закрите", "open-back": "Відкрите"}
    connector_map = {"3.5mm": "3,5 мм", "4.4mm": "4,4 мм", "6.35mm": "6,35 мм",
                     "usb-c": "USB-C", "usb-a": "USB-A", "lightning": "Lightning"}
    plugs = [connector_map[item] for item in (row.get("plugs") or []) if item in connector_map]
    driver_text = tidy(row.get("driver")).replace(",", ".")
    driver_size = quantity(driver_text, "mm")
    # A single reported driver diameter is only comparable when the record names one size.
    single_driver = len(re.findall(r"\d+(?:\.\d+)?\s*mm\b", driver_text, re.I)) == 1 and not re.search(r"\d\s*[x×+]", driver_text)
    return {
        "Тип випромінювача": drivers.get(row.get("driver_type")),
        "Діаметр випромінювача": printed_number(driver_size, "мм") if single_driver and driver_size and 3 <= driver_size <= 120 else None,
        "Акустичне оформлення": fit.get(row.get("back")),
        "Роз’єми": ", ".join(plugs) or None,
    }

def storage_fields(row):
    return {
        "Кеш накопичувача": printed_number(positive(row.get("cache"), 1, 16384), "МБ"),
        "Радіатор": "Так" if re.search(r"\bw/heatsink\b|\bwith heatsink\b", row["name"], re.I) else None,
    }

def video_card_fields(row):
    colors = {"black": "Чорний", "white": "Білий", "silver": "Сріблястий", "gray": "Сірий", "grey": "Сірий",
              "red": "Червоний", "blue": "Синій", "gold": "Золотистий", "pink": "Рожевий", "green": "Зелений"}
    tokens = [part.strip().casefold() for part in (row.get("color") or "").split("/")]
    return {"Колір корпусу": " / ".join(colors[part] for part in tokens) if all(part in colors for part in tokens) else None}

def camera_fields(row):
    video = row.get("video") or {}
    night = row.get("night_vision") or {}
    optics = row.get("lens") or {}
    focal = optics.get("focal_length_mm") if isinstance(optics, dict) else None
    field_of_view = row.get("field_of_view_deg")
    if isinstance(field_of_view, dict):
        field_of_view = field_of_view.get("horizontal")
    if isinstance(field_of_view, str):
        field_of_view = capture(field_of_view, r"(\d+(?:\.\d+)?)\s*(?:°\s*)?(?:horizontal|\(h\))")
    modes = {"ir": "Інфрачервоне", "infrared": "Інфрачервоне", "color": "Кольорове",
             "white_light": "З білим підсвічуванням", "hybrid": "Комбіноване", "dual_light": "Комбіноване", "none": "Відсутнє"}
    resolution = row["resolution"]
    native_resolution = (resolution["max_width"], resolution["max_height"])
    main_stream_fps = {positive(stream.get("fps"), 1, 120) for stream in (video.get("streams") or [])
                       if isinstance(stream, dict) and stream.get("name", "").casefold() in ("main", "main stream")
                       and pixels(stream.get("resolution")) == tuple(sorted(native_resolution))}
    codecs = [item for item in video.get("codecs") or [] if isinstance(item, str) and re.search(r"^(?:H[.\s]?26[45]|MJPEG|MPEG-4|AV1)", item, re.I)]
    return {
        "Відеокодеки": ", ".join(codecs) or None,
        "Частота кадрів за макс. роздільної здатності": printed_number(next(iter(main_stream_fps)), "кадр/с") if len(main_stream_fps) == 1 else None,
        "Максимальна частота кадрів": printed_number(positive(video.get("max_fps"), 1, 120), "кадр/с"),
        "Тип нічного бачення": modes.get(tidy(night.get("type")).casefold()),
        "Горизонтальний кут огляду": printed_number(positive(field_of_view, 10, 360), "°"),
        "Фокусна відстань": printed_number(positive(focal, 0.5, 200), "мм"),
        "Вандалозахист": tidy(row.get("ik_rating")).upper() if re.fullmatch(r"IK\d{2}", tidy(row.get("ik_rating")), re.I) else None,
        "Вага": printed_number(positive(row.get("weight_g"), 10, 25000), "г"),
    }

def file_record(path, expected):
    if digest(path) != expected:
        raise ValueError(f"Input hash mismatch for {path.name}.")
    return path

def enrich_catalog(base_version, raw, supplement, supplement_sources):
    raw_files = {name: file_record(raw / name, sha) for name, sha in base_version["sourceFileSha256"].items()
                 if name != "google-supported-devices.csv"}
    supplements = {name: file_record(supplement / name, record["sha256"]) for name, record in supplement_sources.items()}
    laptop_base = csv_rows(raw_files["laptops.csv"])
    phone_base = {row["index"]: row for row in csv_rows(raw_files["Mobile_dataset_cleaned_v1.csv"])}
    laptop_origins = unique_by(csv_rows(supplements["laptops-raw.csv"]), lambda r: title_key(r["model"]))
    laptop_specs = unique_by(csv_rows(supplements["laptops-details.csv"]), lambda r: title_key(r["Name"]))
    phone_specs = unique_by(csv_rows(supplements["phones-details.csv"]), lambda r: title_key(r["Name"]))

    json_source = lambda name: json.loads(raw_files[name].read_bytes())
    monitors = {row["model"]: row for row in json_source("monitors.json")["monitors"]}
    headphones = {row["id"]: row for row in json_source("headphones.json")}
    cameras = {row["id"]: row for row in json_source("ip-cameras.json")}
    ssd = json_source("ssd.json")
    gpu = json_source("gpu.json")
    sources = base_version["sources"]
    labels = {
        "laptop_base": sources["laptops"]["download"],
        "phone_base": sources["phones"]["download"],
        "laptop_raw": supplement_sources["laptops-raw.csv"]["url"],
        "laptop_detail": supplement_sources["laptops-details.csv"]["url"],
        "phone_detail": supplement_sources["phones-details.csv"]["url"]
    }
    samsung_sku = "REAL-LAP-001D0C7918BE"
    samsung_spec = ("https://www.samsung.com/in/business/computers/galaxy-book/"
                    "galaxy-book5-pro-360-16-inch-ultra-7-16gb-512gb-np960qha-kg1in/")
    coverage = defaultdict(Counter)

    for product in base_version["products"]:
        previous = product["attributes"].copy()
        category = product["source"]
        ref = product["sourceRecord"]
        if category == "laptops":
            original = laptop_base[int(ref) - 2]
            enrich_laptop(product, original, laptop_origins, laptop_specs, labels)
            enrich_apple_laptop(product, original)
            if product["sku"] == samsung_sku:
                if "np960qhakg1in" not in identity(original["model"]):
                    raise ValueError("The Samsung official source applies to NP960QHA-KG1IN.")
                add_attributes(product, {DISPLAY: "AMOLED", REFRESH: "120 Гц", "Назва дисплея": "Dynamic AMOLED 2X",
                                         "Кількість слотів накопичувача": "1"}, samsung_spec, "NP960QHA-KG1IN")
        elif category == "phones":
            enrich_phone(product, phone_base[ref], phone_specs, labels)
        elif category == "monitors":
            add_attributes(product, monitor_fields(monitors[ref]), sources["monitors"]["download"], ref)
        elif category == "headphones":
            add_attributes(product, headphone_fields(headphones[ref]), sources["headphones"]["download"], ref)
        elif category == "cameras":
            add_attributes(product, camera_fields(cameras[ref]), sources["cameras"]["download"], ref)
        elif category == "pcParts":
            file, index = ref.split(":")
            if file == "internal-hard-drive.json":
                add_attributes(product, storage_fields(ssd[int(index) - 1]), sources["pcParts"]["downloads"][0], ref)
            else:
                add_attributes(product, video_card_fields(gpu[int(index) - 1]), sources["pcParts"]["downloads"][1], ref)
        else:
            raise ValueError(f"Unknown source for {product['sku']}.")

        edited = product.get("attributeEvidence", {})
        for field in edited:
            old = previous.get(field)
            if old is not None:
                old_text = f"{field} — {old}."
                new_text = f"{field} — {product['attributes'][field]}."
                product["description"] = product["description"].replace(old_text, new_text, 1)
        coverage[product["type"]].update(edited.keys())

    return {category: dict(sorted(counts.items())) for category, counts in sorted(coverage.items())}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("raw", type=Path, help="Original source exports from the V1 import.")
    parser.add_argument("supplement", type=Path, help="Pinned supplemental exports from the enrichment manifest.")
    parser.add_argument("output", type=Path, help="New V2 catalog snapshot.")
    args = parser.parse_args()

    base_file = BASE_DIR / BASE_NAME
    if args.output.resolve() == base_file.resolve():
        raise ValueError("The experiment's V1 snapshot cannot be the output.")
    snapshot = json.loads(base_file.read_bytes())
    extra_sources = json.loads((BASE_DIR / "catalog-enrichment-sources-20261208.json").read_bytes())
    if len(snapshot["products"]) != 1000:
        raise ValueError("The frozen V1 snapshot must contain 1000 products.")
    fields = enrich_catalog(snapshot, args.raw, args.supplement, extra_sources)
    snapshot.update(version=VERSION, baseVersion=base_file.stem, baseSnapshotSha256=digest(base_file),
                    enrichmentSources=extra_sources, enrichmentCoverage=fields)

    args.output.write_bytes((json.dumps(snapshot, ensure_ascii=False, indent=2) + "\n").encode("utf8"))
    changed_products = sum(bool(product.get("attributeEvidence")) for product in snapshot["products"])
    changed_fields = sum(sum(counts.values()) for counts in fields.values())
    print(f"Updated {changed_fields} attributes across {changed_products} products.")

if __name__ == "__main__":
    main()

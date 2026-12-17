import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [rawDirectory, outputPath] = process.argv.slice(2);
if (!rawDirectory || !outputPath) {
  throw new Error('Usage: node prepare-real-catalog.mjs <source-file-directory> <snapshot.json>');
}

const digest = text => createHash('sha256').update(text).digest('hex');
const bytes = file => readFileSync(join(rawDirectory, file));
const json = file => JSON.parse(bytes(file));
const compare = (a, b) => a < b ? -1 : a > b ? 1 : 0;
const identity = name => String(name ?? '').normalize('NFKC').toLowerCase().replace(/[^\p{L}\p{N}]/gu, '');
const filled = value => value != null && String(value).trim() !== '' && !/^(null|unknown|not stated|n\/?a|nan|none|-|0)$/i.test(String(value).trim());
const clean = value => filled(value) ? String(value).normalize('NFKC').replace(/\s+/g, ' ').trim() : null;
const https = value => typeof value === 'string' && /^https:\/\//i.test(value) ? value : null;
const number = value => filled(value) && Number.isFinite(Number(value)) ? Number(value) : null;
const unit = (value, suffix) => number(value) > 0 ? `${String(number(value)).replace('.', ',')} ${suffix}` : null;
const resolution = (width, height) => number(width) > 0 && number(height) > 0 ? `${width} × ${height}` : null;
const yesNo = value => value === true || value === 'True' ? 'Так' : value === false || value === 'False' ? 'Ні' : null;
const displayBrand = brand => ({
  asus: 'ASUS', hp: 'HP', msi: 'MSI', lg: 'LG', apple: 'Apple', samsung: 'Samsung', xiaomi: 'Xiaomi',
  oneplus: 'OnePlus', google: 'Google', motorola: 'Motorola', iqoo: 'iQOO', hmd: 'HMD', realme: 'realme',
  infinix: 'Infinix', tecno: 'TECNO', oppo: 'OPPO', vivo: 'vivo', lenovo: 'Lenovo', acer: 'Acer',
  dell: 'Dell', honor: 'HONOR', poco: 'POCO', nothing: 'Nothing', cmf: 'CMF', nubia: 'nubia',
}[brand.toLowerCase()] ?? brand);

function readCsv(file, encoding = 'utf8') {
  const content = bytes(file).toString(encoding).replace(/^\uFEFF/, '');
  const rows = [];
  let row = [];
  let value = '';
  let quoted = false;
  for (let i = 0; i < content.length; i++) {
    const ch = content[i];
    if (ch === '"') {
      if (quoted && content[i + 1] === '"') {
        value += '"';
        i++;
      } else quoted = !quoted;
    } else if (!quoted && (ch === ',' || ch === '\n')) {
      row.push(value.replace(/\r$/, ''));
      value = '';
      if (ch === '\n') {
        if (row.some(Boolean)) rows.push(row);
        row = [];
      }
    } else value += ch;
  }
  if (quoted) throw new Error(`Unclosed CSV quote in ${file}`);
  if (value || row.length) rows.push([...row, value.replace(/\r$/, '')]);
  const header = rows.shift();
  return rows.map((values, index) => {
    if (values.length !== header.length) throw new Error(`Invalid CSV row ${index + 2} in ${file}`);
    return Object.fromEntries(header.map((key, i) => [key, values[i]]));
  });
}

const sources = {
  laptops: {
    file: 'laptops.csv', title: 'Laptops Cleaned Dataset', version: '2025-12-05',
    url: 'https://www.kaggle.com/datasets/githubmasterin/laptops-cleaned-dataset',
    download: 'https://raw.githubusercontent.com/abhinavflac/laptops-specs-dataset/main/data/processed/laptops_cleaned.csv',
    license: 'CC0 on Kaggle. Preserve the MIT notice from the repository that hosts this CSV.',
    notice: 'https://github.com/abhinavflac/laptops-specs-dataset/blob/main/LICENSE',
  },
  phones: {
    file: 'Mobile_dataset_cleaned_v1.csv', title: 'Smartprix Mobile Phone Dataset', version: 'Kaggle v4, 2026-09-23',
    url: 'https://www.kaggle.com/datasets/dreamdairy/mobile-phone-dataset-scraped-from-smartprix',
    download: 'https://www.kaggle.com/api/v1/datasets/download/dreamdairy/mobile-phone-dataset-scraped-from-smartprix?datasetVersionNumber=4',
    license: 'MIT declared by the dataset publisher. Specifications sourced from Smartprix.',
  },
  monitors: {
    file: 'monitors.json', title: 'MonitorPicks', version: '2026-12-06 export',
    url: 'https://www.monitorpicks.com/data/', download: 'https://www.monitorpicks.com/data/monitors.json', license: 'CC BY 4.0',
  },
  headphones: {
    file: 'headphones.json', title: 'Ondo', version: '2026-11-15',
    url: 'https://github.com/ondogear/auriculares-dataset',
    download: 'https://raw.githubusercontent.com/ondogear/auriculares-dataset/main/data/auriculares.json', license: 'CC BY 4.0',
  },
  pcParts: {
    files: ['ssd.json', 'gpu.json'], title: 'PC Part Dataset', version: '06ffc8eec068db5e8145e012ad2ec11e56a7c969',
    url: 'https://github.com/docyx/pc-part-dataset',
    downloads: [
      'https://raw.githubusercontent.com/docyx/pc-part-dataset/06ffc8eec068db5e8145e012ad2ec11e56a7c969/data/json/internal-hard-drive.json',
      'https://raw.githubusercontent.com/docyx/pc-part-dataset/06ffc8eec068db5e8145e012ad2ec11e56a7c969/data/json/video-card.json',
    ],
    license: 'MIT declared by the repository. Specifications sourced from PCPartPicker.',
    notice: 'https://github.com/docyx/pc-part-dataset/blob/main/LICENSE',
  },
  cameras: {
    file: 'ip-cameras.json', title: 'CCTV Camera Database', version: 'v2.36.0, 2026-11-28',
    url: 'https://github.com/ch-bas/cctv-camera-database',
    download: 'https://raw.githubusercontent.com/ch-bas/cctv-camera-database/333977b5286867ca28a64b1ebace1b6abe5fa4ee/data/cameras.json',
    license: 'CC0 1.0',
  },
};

const computer = "Комп'ютерна техніка";
const electronics = 'Електроніка';
const types = {
  LAP: { category: computer, type: 'Ноутбук', label: 'Ноутбук', count: 200, source: 'laptops', range: [10999, 89999] },
  PHN: { category: 'Смартфони та аксесуари', type: 'Смартфон', label: 'Смартфон', count: 200, source: 'phones', range: [4099, 59999] },
  MON: { category: computer, type: 'Монітор', label: 'Монітор', count: 120, source: 'monitors', range: [3099, 45999] },
  AUD: { category: electronics, type: 'Навушники', label: 'Навушники', count: 180, source: 'headphones', range: [699, 19999] },
  SSD: { category: computer, type: 'SSD', label: 'SSD', count: 120, source: 'pcParts', range: [1299, 12999] },
  GPU: { category: computer, type: 'Відеокарта', label: 'Відеокарта', count: 80, source: 'pcParts', range: [7999, 119999] },
  CAM: { category: electronics, type: 'IP-камера', label: 'IP-камера', count: 100, source: 'cameras', range: [1599, 16999] },
};

function product(type, brand, model, variant, attributes, row, sourceUrl, sourcePrice) {
  const name = identity(model).startsWith(identity(brand)) ? model : `${brand} ${model}`;
  const key = [identity(brand), identity(model), identity(variant)].join(':');
  return {
    sku: `REAL-${type}-${digest(key).slice(0, 12).toUpperCase()}`,
    category: types[type].category, type: types[type].type, name: variant ? `${name} · ${variant}` : name,
    brand, attributes: Object.fromEntries(Object.entries(attributes).flatMap(([k, v]) => clean(v) ? [[k, clean(v)]] : [])),
    source: types[type].source, sourceRecord: String(row), sourceUrl: https(sourceUrl),
    sourcePrice: number(sourcePrice),
  };
}

const laptopUses = { Gaming: 'Ігровий', 'Thin & Light': 'Тонкий і легкий', Business: 'Для роботи', Everyday: 'Для щоденних задач' };
const laptops = readCsv('laptops.csv').flatMap((x, i) => {
  if (!clean(x.model) || !clean(x.brand) || !clean(x.cpu_model) || !clean(x.gpu_model)
    || number(x.ram_gb) < 4 || number(x.storage_gb) < 128 || number(x.display_size_inch) < 10) return [];
  const cpu = [x.cpu_brand, x.cpu_series, x.cpu_model].map(clean).filter(Boolean).join(' ');
  const gpu = x.gpu_model.toLowerCase().startsWith(x.gpu_brand.toLowerCase()) ? x.gpu_model : `${x.gpu_brand} ${x.gpu_model}`;
  return [product('LAP', displayBrand(x.brand), x.model.trim(), `${x.ram_gb} ГБ / ${x.storage_gb} ГБ`, {
    'Процесор': cpu, 'Відеокарта': gpu, "Оперативна пам’ять": unit(x.ram_gb, 'ГБ'),
    'Накопичувач': unit(x.storage_gb, 'ГБ'), 'Діагональ': unit(x.display_size_inch, '″'),
    'Роздільна здатність': resolution(x.display_width_px, x.display_height_px),
    'Відеопам’ять': unit(x.gpu_vram_gb, 'ГБ'), 'Операційна система': clean(x.os_name),
    'Призначення': laptopUses[x.device_category],
  }, i + 2, null, x.price)];
});

// Marketing names corroborate model existence. They do not corroborate storage, regional configuration or specifications.
const googleNames = new Set(readCsv('google-supported-devices.csv', 'utf16le').flatMap(x => {
  const name = identity(x['Marketing Name']);
  const brand = identity(x['Retail Branding']);
  return name ? [name, brand + name] : [];
}));
const appleModel = /^iphone(?:1[2-7](?:mini|plus|pro(?:max)?|e)?|air)$/;
const phoneBrands = new Set(['apple', 'samsung', 'xiaomi', 'redmi', 'poco', 'motorola', 'google', 'oneplus',
  'honor', 'oppo', 'vivo', 'realme', 'nothing', 'cmf', 'hmd', 'nokia', 'sony', 'asus', 'infinix', 'tecno', 'iqoo']);
const phones = readCsv('Mobile_dataset_cleaned_v1.csv').flatMap(x => {
  const brand = clean(x.brand_name);
  const name = clean(x.model)?.replace(/\s*\([^)]*\)$/, '');
  if (!brand || !phoneBrands.has(brand.toLowerCase()) || !name || !clean(x.processor_model)
    || number(x.ram_capacity) < 3 || number(x.internal_memory) < 64
    || number(x.battrey_capacity) < 2200 || !resolution(x.display_resolution_width_px, x.display_resolution_height_px)) return [];
  const asListed = identity(name);
  const withoutBrand = asListed.replace(new RegExp(`^${identity(brand)}`), '');
  const candidates = [asListed, withoutBrand, asListed.replace(/5g$/, ''), withoutBrand.replace(/5g$/, '')];
  if (brand === 'apple' ? !appleModel.test(withoutBrand) : !candidates.some(candidate => googleNames.has(candidate))) return [];
  if (!/^(Android|iOS)$/i.test(x.operating_system)) return [];
  return [product('PHN', displayBrand(brand), name, `${number(x.ram_capacity)} ГБ / ${number(x.internal_memory)} ГБ`, {
    'Процесор': x.processor_model, 'Оперативна пам’ять': unit(x.ram_capacity, 'ГБ'),
    'Вбудована пам’ять': unit(x.internal_memory, 'ГБ'), 'Акумулятор': unit(x.battrey_capacity, 'мА·год'),
    'Діагональ': unit(x.display_size_inches, '″'), 'Частота оновлення': unit(x.display_refresh_rate_hz, 'Гц'),
    'Роздільна здатність': resolution(x.display_resolution_width_px, x.display_resolution_height_px),
    'Основна камера': unit(x.rear_cam_1, 'Мп'), 'Операційна система': x.operating_system,
    'NFC': yesNo(x.has_nfc), '5G': yesNo(x.has_5g),
  }, x.index, null, x.prices)];
});

const monitors = json('monitors.json').monitors.flatMap(x => {
  const pixels = String(x.resolution).match(/^(\d+)\s*[x×]\s*(\d+)$/i);
  if (!pixels || !clean(x.panel) || !number(x.size) || !number(x.refresh_rate)) return [];
  return [product('MON', x.brand, x.name, '', {
    'Діагональ': unit(x.size, '″'), 'Роздільна здатність': resolution(pixels[1], pixels[2]),
    'Матриця': x.panel, 'Частота оновлення': unit(x.refresh_rate, 'Гц'), 'Час відгуку GtG': clean(x.response_gtg)?.replace(/\bms\b/i, 'мс'),
    'Порти': x.ports, 'USB-C Power Delivery': unit(x.usb_c_power, 'Вт'), 'HDR': x.hdr === 'None' ? 'Ні' : x.hdr,
  }, x.model, x.url, x.size * x.refresh_rate * (Number(pixels[1]) / 1920))];
});

const audioFormats = { 'over-ear': 'Повнорозмірні', 'on-ear': 'Накладні', earbuds: 'TWS', 'in-ear': 'Внутрішньоканальні', 'open-ear': 'Відкриті' };
const audioLinks = { bluetooth: 'Bluetooth', wired: 'Дротове', dongle: 'Радіоадаптер 2,4 ГГц' };
const headphones = json('headphones.json').flatMap(x => {
  if (!https(x.official_url) || x.release_year < 2022 || x.release_year > 2026 || !x.connection?.length || !audioFormats[x.form]) return [];
  return [product('AUD', x.brand, x.model, '', {
    'Формат': audioFormats[x.form], 'Підключення': x.connection.map(link => audioLinks[link]).filter(Boolean).join(', '),
    'Активне шумозаглушення (ANC)': yesNo(x.anc), 'Мікрофон': x.mic == null ? null : yesNo(x.mic !== 'none'),
    'Підключення до двох пристроїв': yesNo(x.multipoint), 'Кодеки': x.codecs?.join(', '),
    'Вага': unit(x.weight_g, 'г'), 'Імпеданс': unit(x.impedance_ohm, 'Ом'), 'Ступінь захисту': x.water,
    'Рік випуску': x.release_year, 'Заявлена максимальна автономність': unit(x.battery_hours, 'год'),
  }, x.id, x.official_url, null)];
});

const storageBrand = /^(Western Digital|Solidigm|Samsung|Kingston|Crucial|Seagate|Corsair|Lexar|SanDisk|ADATA|TEAMGROUP|Patriot|Transcend|Kioxia|PNY|Sabrent|Silicon Power|GIGABYTE|Micron|Intel|HP|MSI|Verbatim|Apacer|Inland|SK Hynix|Zotac|Mushkin|OCZ)\b/i;
const ssd = json('ssd.json').flatMap((x, i) => {
  const brand = x.name.match(storageBrand)?.[1];
  if (!brand || x.type !== 'SSD' || x.capacity < 480 || x.capacity > 4096
    || !['M.2-2280', '2.5"'].includes(x.form_factor) || !/^(M\.2 PCIe [345]|(?:M\.2 )?SATA)/.test(x.interface)) return [];
  return [product('SSD', brand, x.name, unit(x.capacity, 'ГБ'), {
    'Місткість': unit(x.capacity, 'ГБ'), 'Форм-фактор': x.form_factor, 'Інтерфейс': x.interface,
  }, `internal-hard-drive.json:${i + 1}`, null, x.price ?? x.capacity / 12)];
});

const cardBrand = /^(Gigabyte|MSI|ASUS|Sapphire|PowerColor|XFX|Zotac|PNY|Palit|Gainward|NVIDIA|AMD|ASRock|Intel|Sparkle|Acer|Inno3D|GALAX|Colorful|KFA2|EVGA|Leadtek|Biostar)\b/i;
const graphics = json('gpu.json').flatMap((x, i) => {
  const brand = x.name.match(cardBrand)?.[1];
  if (!brand || !/^(GeForce RTX [45]|Radeon RX [79]|Arc B[0-9])/.test(x.chipset) || x.memory < 6 || !(x.length > 0)) return [];
  const model = identity(x.name).includes(identity(x.chipset)) ? x.name : `${x.name} ${x.chipset}`;
  return [product('GPU', displayBrand(brand), model, unit(x.memory, 'ГБ'), {
    'Графічний чип': x.chipset, 'Відеопам’ять': unit(x.memory, 'ГБ'), 'Довжина': unit(x.length, 'мм'),
    'Базова частота GPU': unit(x.core_clock, 'МГц'), 'Максимальна частота GPU': unit(x.boost_clock, 'МГц'),
  }, `video-card.json:${i + 1}`, null, x.price ?? x.memory * 37)];
});

const consumerBrands = new Set(['reolink','eufy','tp-link','tapo','ezviz','imou','dahua','hikvision','uniview','amcrest','arlo','aqara','ring','wyze','ubiquiti','annke','lorex']);
const cameraLinks = { wifi: 'Wi-Fi', ethernet: 'Ethernet', cellular: 'Мобільна мережа' };
const cameraBodies = { bullet: 'Циліндрична', dome: 'Купольна', ptz: 'Поворотна PTZ', turret: 'Turret', 'dual-lens': 'З двома об’єктивами', floodlight: 'З прожектором' };
const cameras = json('ip-cameras.json').flatMap(x => {
  const vendorUrl = x.sources?.map(s => https(typeof s === 'string' ? s : s?.url)).find(Boolean);
  if (!consumerBrands.has(x.brand?.toLowerCase()) || !vendorUrl || !x.last_verified?.startsWith('2026')
    || (x.release_year != null && x.release_year < 2021)
    || !cameraBodies[x.type] || !x.resolution?.megapixels
    || !resolution(x.resolution.max_width, x.resolution.max_height)
    || !x.connectivity?.some(link => cameraLinks[link])) return [];
  return [product('CAM', x.brand, x.model, '', {
    'Корпус': cameraBodies[x.type], 'Роздільна здатність': resolution(x.resolution.max_width, x.resolution.max_height),
    'Сенсор': unit(x.resolution.megapixels, 'Мп'), 'Підключення': x.connectivity.map(link => cameraLinks[link]).filter(Boolean).join(', '),
    'Живлення PoE': x.power_source?.includes('poe') ? 'Так' : null,
    'Ступінь захисту': x.ip_rating, 'Встановлення': x.environment?.map(s => ({ outdoor: 'На вулиці', indoor: 'У приміщенні' })[s]).filter(Boolean).join(', '),
    'Дальність нічного бачення': unit(x.night_vision?.range_m, 'м'),
    'Двостороннє аудіо': yesNo(x.audio?.two_way), 'Підтримувані протоколи': x.protocols?.map(s => s.toUpperCase()).join(', '),
    'Карта пам’яті microSD': unit(x.storage?.max_microsd_gb, 'ГБ'), 'Рік випуску': x.release_year,
  }, x.id, vendorUrl, null)];
});

function makeSelection(candidates, type) {
  const deduped = [...new Map(candidates.sort((a, b) => compare(a.sku, b.sku)).map(x => [x.sku, x])).values()];
  const groups = new Map();
  for (const item of deduped) {
    const brand = identity(item.brand);
    if (!groups.has(brand)) groups.set(brand, []);
    groups.get(brand).push(item);
  }
  const selected = [];
  const brandGroups = [...groups.values()].sort((a, b) => b.length - a.length || compare(a[0].brand, b[0].brand));
  for (let i = 0; selected.length < type.count && i < deduped.length; i++) {
    for (const group of brandGroups) {
      if (group[i]) selected.push(group[i]);
      if (selected.length === type.count) break;
    }
  }
  if (selected.length !== type.count) throw new Error(`${type.type}: only ${selected.length} distinct candidates for ${type.count} places`);
  const priced = selected.filter(x => x.sourcePrice > 0).sort((a, b) => a.sourcePrice - b.sourcePrice || compare(a.sku, b.sku));
  const priceRanks = new Map(priced.map((x, i) => [x.sku, i / Math.max(1, priced.length - 1)]));
  return selected.sort((a, b) => compare(a.sku, b.sku)).map(({ sourcePrice, ...x }) => {
    const seed = Number.parseInt(x.sku.slice(-8), 16);
    const rank = priceRanks.get(x.sku) ?? (seed % 1000) / 999;
    const [minPrice, maxPrice] = type.range;
    const price = Math.floor((minPrice + (maxPrice - minPrice) * rank ** 2) / 100) * 100 + 99;
    const details = Object.entries(x.attributes).slice(0, 8).map(([key, value]) => `${key} — ${value}`).join('. ');
    return { ...x, description: `${type.label} ${x.name}. ${details}.`, price, stockQuantity: 1 + (seed % 30) };
  });
}

const candidates = { LAP: laptops, PHN: phones, MON: monitors, AUD: headphones, SSD: ssd, GPU: graphics, CAM: cameras };
const products = Object.entries(types).flatMap(([key, type]) => {
  const selection = makeSelection(candidates[key], type);
  console.log(`${key}: ${selection.length} / ${candidates[key].length} candidates in ${new Set(selection.map(x => x.brand)).size} brands`);
  return selection;
});

const fileHashes = Object.fromEntries(
  [...Object.values(sources).flatMap(s => s.files ?? [s.file]), 'google-supported-devices.csv'].map(file => [file, digest(bytes(file))]),
);
writeFileSync(outputPath, JSON.stringify({
  version: 'shoprag-real-1000-20261206',
  priceAndStock: 'Демонстраційні ціни в гривнях і залишки. Технічні характеристики відібрані з наведених джерел.',
  sources,
  validationSources: ['https://support.google.com/googleplay/answer/1727131', 'https://support.apple.com/en-us/108044'],
  sourceFileSha256: fileHashes,
  products,
}, null, 2) + '\n', 'utf8');

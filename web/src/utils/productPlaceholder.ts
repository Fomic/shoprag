const categoryColors = ['#d9e5dd', '#f2dfc8', '#dce5f2', '#ece0ef', '#e7e7cf', '#f1dfe0'];

export function productPlaceholder(name: string, categoryId = '', variant: 'primary' | 'secondary' = 'primary'): string {
  const initials = name.trim().split(/\s+/).slice(0, 2).map((part) => part[0]?.toLocaleUpperCase('uk-UA') ?? '').join('') || 'К';
  let hash = 0;
  for (const character of categoryId || name) hash = (hash * 31 + character.charCodeAt(0)) | 0;
  const offset = variant === 'secondary' ? 2 : 0;
  const color = categoryColors[(Math.abs(hash) + offset) % categoryColors.length] ?? categoryColors[0];
  const decoration = variant === 'secondary'
    ? '<rect x="170" y="105" width="460" height="360" rx="180" fill="#ffffff" fill-opacity=".22"/><circle cx="400" cy="285" r="132" fill="#ffffff" fill-opacity=".22"/>'
    : '<circle cx="650" cy="120" r="150" fill="#ffffff" fill-opacity=".28"/><path d="M0 470Q180 390 370 500T800 450V600H0Z" fill="#ffffff" fill-opacity=".28"/>';
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 600"><rect width="800" height="600" rx="36" fill="${color}"/>${decoration}<text x="400" y="350" text-anchor="middle" dominant-baseline="middle" font-family="Arial,sans-serif" font-size="150" font-weight="700" fill="#28332d" fill-opacity=".78">${escapeXml(initials)}</text></svg>`;
  return `data:image/svg+xml,${encodeURIComponent(svg)}`;
}

function escapeXml(value: string): string {
  return value.replace(/[&<>"']/g, (character) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' })[character] ?? character);
}

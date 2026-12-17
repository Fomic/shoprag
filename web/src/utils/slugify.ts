export function slugify(value: string): string {
  return value.toLocaleLowerCase('uk-UA').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^\p{L}\p{N}]+/gu, '-').replace(/^-|-$/g, '');
}

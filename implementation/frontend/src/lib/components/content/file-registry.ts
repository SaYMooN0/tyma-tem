const numberFormat = new Intl.NumberFormat("ru", { maximumFractionDigits: 1 });

export function fileSize(bytes: number) {
  if (bytes < 1024) return `${bytes} Б`;
  const units = ["КБ", "МБ", "ГБ"];
  const power = Math.min(units.length, Math.floor(Math.log(bytes) / Math.log(1024)));
  return `${numberFormat.format(bytes / 1024 ** power)} ${units[power - 1]}`;
}

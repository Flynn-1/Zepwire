const FORMULA_PREFIX_PATTERN = /^[\s]*[=+\-@\t\r]/;

/**
 * Escapes a single CSV cell and mitigates CSV / spreadsheet formula injection
 * by prefixing cells beginning with =, +, -, @, tab, or CR with a single quote.
 */
export function sanitizeCsvCell(value: unknown): string {
  const raw = String(value ?? '');
  const neutralized = FORMULA_PREFIX_PATTERN.test(raw) ? `'${raw}` : raw;
  return `"${neutralized.replace(/"/g, '""')}"`;
}

export function buildCsvDocument(headers: string[], rows: unknown[][]): string {
  const headerLine = headers.map(sanitizeCsvCell).join(',');
  const rowLines = rows.map(row => row.map(sanitizeCsvCell).join(','));
  return [headerLine, ...rowLines].join('\n');
}

export interface WarrantyVendorInfo {
  vendor: string;
  url: string;
}

export interface WarrantyStatus {
  kind: 'expired' | 'expiring' | 'active' | 'unknown';
  label: string;
  daysRemaining?: number;
}

export function getWarrantyLookupInfo(input: {
  manufacturer?: string;
  brandModel?: string;
  model?: string;
  os?: string;
  serial?: string;
}): WarrantyVendorInfo | null {
  const hay = `${input.manufacturer || ''} ${input.brandModel || ''} ${input.model || ''} ${input.os || ''}`.toLowerCase();
  const serial = (input.serial || '').trim();
  const encodedSerial = encodeURIComponent(serial);

  if (hay.includes('apple') || hay.includes('macbook') || hay.includes('imac') || hay.includes('mac mini') || hay.includes('mac studio') || hay.includes('mac pro') || hay.includes('darwin') || hay.includes('macos')) {
    return { vendor: 'Apple', url: 'https://checkcoverage.apple.com/' };
  }
  if (hay.includes('alienware')) {
    return {
      vendor: 'Alienware',
      url: serial
        ? `https://www.dell.com/support/home/en-us/product-support/servicetag/${encodedSerial}/overview`
        : 'https://www.dell.com/support/home/en-us',
    };
  }
  if (hay.includes('dell')) {
    return {
      vendor: 'Dell',
      url: serial
        ? `https://www.dell.com/support/home/en-us/product-support/servicetag/${encodedSerial}/overview`
        : 'https://www.dell.com/support/home/en-us',
    };
  }
  if (hay.includes('hewlett') || /\bhp\b/.test(hay) || hay.includes('hp inc')) {
    return { vendor: 'HP', url: 'https://support.hp.com/check-warranty' };
  }
  if (hay.includes('lenovo') || hay.includes('thinkpad') || hay.includes('thinkcentre') || hay.includes('ideapad')) {
    return {
      vendor: 'Lenovo',
      url: serial
        ? `https://pcsupport.lenovo.com/us/en/products/${encodedSerial}/warranty`
        : 'https://pcsupport.lenovo.com/us/en/warranty-lookup',
    };
  }
  if (hay.includes('acer')) {
    return { vendor: 'Acer', url: 'https://www.acer.com/us-en/support/product-support' };
  }
  if (hay.includes('asus') || hay.includes('rog ')) {
    return { vendor: 'ASUS', url: 'https://www.asus.com/support/warranty-status-inquiry/' };
  }
  if (hay.includes('toshiba') || hay.includes('dynabook')) {
    return { vendor: 'Toshiba', url: 'https://support.dynabook.com/warranty' };
  }
  if (hay.includes('samsung')) {
    return { vendor: 'Samsung', url: 'https://www.samsung.com/us/support/warranty/' };
  }
  if (/\bmsi\b/.test(hay) || hay.includes('micro-star')) {
    return { vendor: 'MSI', url: 'https://www.msi.com/page/warranty' };
  }
  if (hay.includes('razer') || hay.includes('razor')) {
    return { vendor: 'Razer', url: 'https://mysupport.razer.com/' };
  }
  if (hay.includes('gigabyte') || hay.includes('aorus')) {
    return { vendor: 'Gigabyte', url: 'https://www.gigabyte.com/Support/Consumer/Warranty' };
  }
  if (hay.includes('microsoft') || hay.includes('surface')) {
    return { vendor: 'Microsoft', url: 'https://account.microsoft.com/devices' };
  }
  return null;
}

export function getWarrantyStatus(dateValue?: string | null): WarrantyStatus {
  if (!dateValue || dateValue === 'N/A') {
    return { kind: 'unknown', label: 'Unknown' };
  }
  const parsed = new Date(dateValue);
  if (Number.isNaN(parsed.getTime())) {
    return { kind: 'unknown', label: 'Unknown' };
  }
  const now = new Date();
  now.setHours(0, 0, 0, 0);
  parsed.setHours(0, 0, 0, 0);
  const diffDays = Math.ceil((parsed.getTime() - now.getTime()) / (1000 * 60 * 60 * 24));
  if (diffDays < 0) {
    return { kind: 'expired', label: 'Expired', daysRemaining: diffDays };
  }
  if (diffDays <= 30) {
    return { kind: 'expiring', label: `Expiring in ${diffDays}d`, daysRemaining: diffDays };
  }
  return { kind: 'active', label: 'Active', daysRemaining: diffDays };
}

export function addYearsIso(baseDate: string | undefined | null, years: number): string {
  const start = baseDate && !Number.isNaN(new Date(baseDate).getTime()) ? new Date(baseDate) : new Date();
  start.setFullYear(start.getFullYear() + years);
  return start.toISOString().slice(0, 10);
}

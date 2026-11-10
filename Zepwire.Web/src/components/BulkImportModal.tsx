/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
import React, { useState, useRef, useCallback } from 'react';
import {
  X, Upload, FileText, Download, AlertCircle,
  CheckCircle2, Loader2, Check
} from 'lucide-react';
import { api } from '../lib/api';

interface BulkImportModalProps {
  onClose: () => void;
  onImportComplete: () => void;
}

// All possible importable fields
const ALL_IMPORT_FIELDS = [
  { key: 'hostname',           label: 'Hostname',            required: true },
  { key: 'brandModel',         label: 'Brand & Model',       required: true },
  { key: 'serial',             label: 'Serial Number',       required: true },
  { key: 'category',           label: 'Category',            required: false },
  { key: 'status',             label: 'Status',              required: false },
  { key: 'group',              label: 'Device Group',        required: false },
  { key: 'assignedTo',         label: 'Assigned To',         required: false },
  { key: 'os',                 label: 'OS Type',             required: false },
  { key: 'cpu',                label: 'CPU',                 required: false },
  { key: 'ram',                label: 'RAM',                 required: false },
  { key: 'storage',            label: 'Storage',             required: false },
  { key: 'macAddress',         label: 'MAC Address',         required: false },
  { key: 'cost',               label: 'Cost',                required: false },
  { key: 'purchaseDate',       label: 'Purchase Date',       required: false },
  { key: 'warrantyExpiration', label: 'Warranty Expiration', required: false },
  { key: 'department',         label: 'Department',          required: false },
  { key: 'notes',              label: 'Notes',               required: false },
  { key: 'id',                 label: 'Asset ID',            required: false },
];

const HEADER_MAP: Record<string, string> = {
  'hostname': 'hostname', 'device / hostname': 'hostname', 'device name': 'hostname', 'computer name': 'hostname',
  'asset id': 'id', 'id': 'id',
  'brand & model': 'brandModel', 'brand': 'brandModel', 'model': 'brandModel', 'brandmodel': 'brandModel',
  'serial number': 'serial', 'serial': 'serial',
  'category': 'category',
  'status': 'status',
  'device group': 'group', 'group': 'group',
  'assigned to': 'assignedTo', 'assigned user': 'assignedTo', 'assignedto': 'assignedTo',
  'os type': 'os', 'os': 'os',
  'specifications': 'specSummary', 'spec summary': 'specSummary',
  'cpu': 'cpu', 'ram': 'ram', 'storage': 'storage',
  'mac address': 'macAddress', 'mac': 'macAddress',
  'cost': 'cost',
  'purchase date': 'purchaseDate', 'purchasedate': 'purchaseDate',
  'warranty expiration': 'warrantyExpiration', 'warranty': 'warrantyExpiration',
  'department': 'department', 'notes': 'notes'
};

function parseCSVRaw(text: string): { rawHeaders: string[]; mappedHeaders: string[]; rows: Record<string, string>[] } {
  const lines = text.trim().split(/\r?\n/);
  if (lines.length < 2) return { rawHeaders: [], mappedHeaders: [], rows: [] };

  const rawHeaders = lines[0].split(',').map(h => h.trim().replace(/^"|"$/g, ''));
  const mappedHeaders = rawHeaders.map(h => HEADER_MAP[h.toLowerCase().trim()] || h);
  const rows: Record<string, string>[] = [];

  for (let i = 1; i < lines.length; i++) {
    if (!lines[i].trim()) continue;
    const fields: string[] = [];
    let current = '';
    let inQuotes = false;
    for (const ch of lines[i]) {
      if (ch === '"') { inQuotes = !inQuotes; }
      else if (ch === ',' && !inQuotes) { fields.push(current.trim().replace(/^"|"$/g, '')); current = ''; }
      else { current += ch; }
    }
    fields.push(current.trim().replace(/^"|"$/g, ''));
    if (fields.length === 0 || (fields.length === 1 && fields[0] === '')) continue;
    const obj: Record<string, string> = {};
    mappedHeaders.forEach((key, idx) => { obj[key] = fields[idx] ?? ''; });
    if (!obj.id && obj.hostname) obj.id = obj.hostname;
    if (!obj.hostname && obj.id) obj.hostname = obj.id;
    rows.push(obj);
  }
  return { rawHeaders, mappedHeaders, rows };
}

function validateRows(rows: Record<string, string>[], selectedFields: Set<string>): string[] {
  const errors: string[] = [];
  rows.forEach((row, idx) => {
    const identifier = row.hostname || row.id;
    if (!identifier?.trim()) errors.push(`Row ${idx + 1}: Hostname or Asset ID is required`);
    if (selectedFields.has('brandModel') && !row.brandModel?.trim()) errors.push(`Row ${idx + 1}: Brand & Model is required`);
    if (selectedFields.has('serial') && !row.serial?.trim()) errors.push(`Row ${idx + 1}: Serial number is required`);
    if (row.status?.trim()) {
      const s = row.status.trim().toLowerCase();
      if (!['online', 'offline', 'assigned', 'available', 'maintenance', 'retired'].includes(s)) {
        errors.push(`Row ${idx + 1}: Invalid status "${row.status}"`);
      }
    }
  });
  return errors;
}

function downloadTemplate(selectedFields: Set<string>) {
  const ordered = ALL_IMPORT_FIELDS.filter(f => selectedFields.has(f.key));
  if (ordered.length === 0) return;
  const headers = ordered.map(f => f.label);
  const sampleRow = ordered.map(f => {
    const samples: Record<string, string> = {
      hostname: 'WORKSTATION-01', brandModel: 'Dell XPS 15', serial: 'SN12345678',
      category: 'Laptops', status: 'Online', group: 'Unassigned', assignedTo: 'John Doe',
      os: 'Windows', cpu: 'Intel Core i9', ram: '32 GB', storage: '1000 GB',
      macAddress: 'AA:BB:CC:DD:EE:FF', cost: '2199', purchaseDate: '2024-01-01',
      warrantyExpiration: '2027-01-01', department: 'Engineering', notes: '', id: 'LPT-0001'
    };
    return samples[f.key] || '';
  });
  const csvContent = [headers.join(','), sampleRow.map(c => `"${c}"`).join(',')].join('\n');
  const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = 'zepwire_import_template.csv';
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  URL.revokeObjectURL(url);
}

export default function BulkImportModal({ onClose, onImportComplete }: BulkImportModalProps) {
  const [dragging, setDragging] = useState(false);
  const [fileName, setFileName] = useState('');
  const [allRows, setAllRows] = useState<Record<string, string>[]>([]);
  const [detectedHeaders, setDetectedHeaders] = useState<string[]>([]);
  const [validationErrors, setValidationErrors] = useState<string[]>([]);
  const [step, setStep] = useState<'fields' | 'upload' | 'preview' | 'done'>('fields');
  const [importing, setImporting] = useState(false);
  const [importResult, setImportResult] = useState<{ created: number; updated: number; total: number } | null>(null);
  const [importError, setImportError] = useState('');
  const fileInputRef = useRef<HTMLInputElement>(null);

  // Field selection state
  const [selectedFields, setSelectedFields] = useState<Set<string>>(
    new Set(ALL_IMPORT_FIELDS.filter(f => f.required || ['category', 'status', 'group', 'assignedTo', 'os', 'cost'].includes(f.key)).map(f => f.key))
  );

  const toggleField = (key: string) => {
    const field = ALL_IMPORT_FIELDS.find(f => f.key === key);
    if (field?.required) return; // required fields can't be deselected
    setSelectedFields(prev => {
      const next = new Set(prev);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  };

  const selectAll = () => setSelectedFields(new Set(ALL_IMPORT_FIELDS.map(f => f.key)));
  const clearOptional = () => setSelectedFields(new Set(ALL_IMPORT_FIELDS.filter(f => f.required).map(f => f.key)));

  const processFile = useCallback((file: File) => {
    if (!file.name.endsWith('.csv')) {
      setValidationErrors(['Please upload a .csv file.']);
      return;
    }
    setFileName(file.name);
    const reader = new FileReader();
    reader.onload = (e) => {
      const text = e.target?.result as string;
      const { mappedHeaders, rows } = parseCSVRaw(text);
      const errors = validateRows(rows, selectedFields);
      setAllRows(rows);
      setDetectedHeaders(mappedHeaders);
      setValidationErrors(errors);
      setStep('preview');
    };
    reader.readAsText(file);
  }, [selectedFields]);

  const handleDrop = useCallback((e: React.DragEvent) => {
    e.preventDefault();
    setDragging(false);
    const file = e.dataTransfer.files[0];
    if (file) processFile(file);
  }, [processFile]);

  const handleFileInput = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (file) processFile(file);
  };

  // Filter rows to only selected fields
  const filteredRows = allRows.map(row => {
    const filtered: Record<string, string> = {};
    selectedFields.forEach(key => { filtered[key] = row[key] || ''; });
    return filtered;
  });

  const handleImport = async () => {
    setImporting(true);
    setImportError('');
    try {
      const assets = filteredRows.map(row => {
        const idVal = (row.id || row.hostname || `ASSET-${Date.now()}`).trim();
        const hostVal = (row.hostname || row.id || idVal).trim();
        let statusVal = 'Available';
        if (row.status) {
          const s = row.status.trim().toLowerCase();
          if (s === 'assigned') statusVal = 'Assigned';
          else if (s === 'maintenance') statusVal = 'Maintenance';
          else if (s === 'retired') statusVal = 'Retired';
          else statusVal = 'Available';
        }
        return {
          id: idVal,
          hostname: hostVal,
          brandModel: row.brandModel?.trim() || 'Generic Asset',
          specSummary: row.specSummary?.trim() || `${row.os || 'Windows'}, ${row.ram || '8GB RAM'}`,
          serial: row.serial?.trim() || `SN-${idVal}`,
          category: row.category?.trim() || 'Desktops',
          status: statusVal,
          assignedTo: row.assignedTo?.trim() || 'Unassigned',
          cpu: row.cpu?.trim() || '',
          ram: row.ram?.trim() || '',
          storage: row.storage?.trim() || '',
          display: row.display?.trim() || '',
          macAddress: row.macAddress?.trim() || '',
          purchaseDate: row.purchaseDate?.trim() || new Date().toISOString().split('T')[0],
          warrantyExpiration: row.warrantyExpiration?.trim() || 'N/A',
          cost: parseFloat(row.cost || '0') || 0,
          department: row.department?.trim() || undefined,
          group: row.group?.trim() || undefined,
          notes: row.notes?.trim() || undefined,
        };
      });
      const result = await api.bulkImportAssets(assets);
      setImportResult(result);
      setStep('done');
      onImportComplete();
    } catch (err: any) {
      setImportError(err.message || 'Import failed');
    } finally {
      setImporting(false);
    }
  };

  const resetToFields = () => {
    setAllRows([]); setDetectedHeaders([]); setValidationErrors([]);
    setFileName(''); setStep('fields'); setImportError(''); setImportResult(null);
  };

  const hasErrors = validationErrors.length > 0;
  const previewCols = ALL_IMPORT_FIELDS.filter(f => selectedFields.has(f.key)).slice(0, 6);

  const stepLabels: Record<string, string> = {
    fields: 'Step 1 of 3 — Select Fields',
    upload: 'Step 2 of 3 — Upload File',
    preview: 'Step 3 of 3 — Review & Import',
    done: 'Done',
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4" style={{ backgroundColor: 'rgba(0,0,0,0.6)' }}>
      <div
        className="relative w-full max-w-4xl rounded-2xl shadow-2xl overflow-hidden flex flex-col"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)', maxHeight: '90vh' }}
      >
        {/* Header */}
        <div className="flex items-center justify-between px-6 py-4 border-b shrink-0" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
          <div className="flex items-center gap-3">
            <div className="w-8 h-8 rounded-lg flex items-center justify-center" style={{ backgroundColor: 'var(--accent)' }}>
              <Upload size={16} style={{ color: 'var(--accent-fg)' }} />
            </div>
            <div>
              <h2 className="font-sans text-sm font-bold" style={{ color: 'var(--text-primary)' }}>Bulk Import Assets</h2>
              <p className="font-mono text-[9px] uppercase tracking-widest" style={{ color: 'var(--text-muted)' }}>{stepLabels[step]}</p>
            </div>
          </div>
          <button type="button" onClick={onClose} className="p-1.5 rounded-lg transition-colors cursor-pointer" style={{ color: 'var(--text-muted)' }}>
            <X size={18} />
          </button>
        </div>

        {/* Body */}
        <div className="overflow-y-auto flex-1 p-6 space-y-6">

          {/* ── Step: Select Fields ── */}
          {step === 'fields' && (
            <div className="space-y-5">
              <div>
                <p className="font-sans text-xs font-semibold mb-1" style={{ color: 'var(--text-primary)' }}>
                  Choose which fields to import from your CSV file.
                </p>
                <p className="font-sans text-[11px]" style={{ color: 'var(--text-muted)' }}>
                  Required fields are always included. You can deselect optional ones you don't need.
                </p>
              </div>

              <div className="flex items-center justify-between">
                <p className="font-mono text-[9px] uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                  {selectedFields.size} of {ALL_IMPORT_FIELDS.length} fields selected
                </p>
                <div className="flex gap-3">
                  <button type="button" onClick={selectAll} className="text-xs font-bold cursor-pointer hover:underline" style={{ color: 'var(--accent)' }}>Select All</button>
                  <button type="button" onClick={clearOptional} className="text-xs font-bold cursor-pointer hover:underline" style={{ color: 'var(--text-muted)' }}>Required Only</button>
                </div>
              </div>

              <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                {ALL_IMPORT_FIELDS.map(field => {
                  const isSelected = selectedFields.has(field.key);
                  return (
                    <button
                      key={field.key}
                      type="button"
                      onClick={() => toggleField(field.key)}
                      className="flex items-center gap-2.5 px-3 py-2.5 rounded-xl border text-left transition-all cursor-pointer"
                      style={{
                        borderColor: isSelected ? 'var(--accent)' : 'var(--border)',
                        backgroundColor: isSelected ? 'color-mix(in srgb, var(--accent) 8%, transparent)' : 'var(--bg-app)',
                        opacity: field.required ? 1 : 1,
                      }}
                    >
                      <div
                        className="w-4 h-4 rounded flex items-center justify-center shrink-0"
                        style={{
                          backgroundColor: isSelected ? 'var(--accent)' : 'transparent',
                          border: `1.5px solid ${isSelected ? 'var(--accent)' : 'var(--border)'}`,
                        }}
                      >
                        {isSelected && <Check size={10} style={{ color: 'var(--accent-fg)' }} strokeWidth={3} />}
                      </div>
                      <div className="min-w-0">
                        <p className="font-sans text-xs font-medium leading-tight truncate" style={{ color: isSelected ? 'var(--text-primary)' : 'var(--text-muted)' }}>
                          {field.label}
                        </p>
                        {field.required && (
                          <p className="font-mono text-[8px] uppercase tracking-wider mt-0.5" style={{ color: 'var(--accent)' }}>Required</p>
                        )}
                      </div>
                    </button>
                  );
                })}
              </div>

              {/* Template download note */}
              <div className="flex items-center justify-between p-4 rounded-xl border" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                <div className="flex items-center gap-3">
                  <FileText size={18} className="text-sky-500 shrink-0" />
                  <div>
                    <p className="font-sans text-xs font-semibold" style={{ color: 'var(--text-primary)' }}>Download template with selected fields</p>
                    <p className="font-sans text-[11px]" style={{ color: 'var(--text-muted)' }}>The template will only include the columns you selected above.</p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => downloadTemplate(selectedFields)}
                  className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold border cursor-pointer shrink-0 ml-4"
                  style={{ borderColor: 'var(--border)', color: 'var(--text-primary)', backgroundColor: 'var(--bg-surface)' }}
                >
                  <Download size={13} />
                  Template
                </button>
              </div>
            </div>
          )}

          {/* ── Step: Upload ── */}
          {step === 'upload' && (
            <div className="space-y-6">
              <div
                onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
                onDragLeave={() => setDragging(false)}
                onDrop={handleDrop}
                onClick={() => fileInputRef.current?.click()}
                className={`border-2 border-dashed rounded-2xl p-12 text-center cursor-pointer transition-all flex flex-col items-center justify-center gap-3 ${
                  dragging ? 'border-sky-500 bg-sky-500/5' : 'hover:border-sky-500/50'
                }`}
                style={{ borderColor: dragging ? undefined : 'var(--border)', backgroundColor: 'var(--bg-app)' }}
              >
                <input ref={fileInputRef} type="file" accept=".csv" className="hidden" onChange={handleFileInput} />
                <div className="w-12 h-12 rounded-full flex items-center justify-center" style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
                  <Upload size={22} className="text-sky-500" />
                </div>
                <div>
                  <p className="font-sans text-xs font-bold" style={{ color: 'var(--text-primary)' }}>
                    Drop your CSV here, or <span className="text-sky-500 hover:underline">browse</span>
                  </p>
                  <p className="font-sans text-[11px] mt-1" style={{ color: 'var(--text-muted)' }}>
                    Expects {selectedFields.size} column{selectedFields.size !== 1 ? 's' : ''} matching your field selection
                  </p>
                </div>
              </div>
            </div>
          )}

          {/* ── Step: Preview ── */}
          {step === 'preview' && (
            <div className="space-y-4">
              <div className="flex items-center justify-between">
                <div>
                  <p className="font-sans text-xs font-bold" style={{ color: 'var(--text-primary)' }}>File: {fileName}</p>
                  <p className="font-sans text-[11px]" style={{ color: 'var(--text-muted)' }}>{allRows.length} rows · {selectedFields.size} fields selected</p>
                </div>
                <button type="button" onClick={() => setStep('upload')} className="text-xs font-bold text-sky-500 hover:underline cursor-pointer">
                  Upload different file
                </button>
              </div>

              {hasErrors && (
                <div className="p-4 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs space-y-1">
                  <div className="flex items-center gap-2 font-bold"><AlertCircle size={15} /><span>Validation errors:</span></div>
                  <ul className="list-disc list-inside text-[11px] space-y-0.5 max-h-24 overflow-y-auto">
                    {validationErrors.map((err, i) => <li key={i}>{err}</li>)}
                  </ul>
                </div>
              )}

              {importError && (
                <div className="p-4 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs flex items-center gap-2 font-bold">
                  <AlertCircle size={15} /><span>{importError}</span>
                </div>
              )}

              <div className="border rounded-xl overflow-hidden" style={{ borderColor: 'var(--border)' }}>
                <div className="max-h-60 overflow-auto">
                  <table className="w-full text-left border-collapse text-xs">
                    <thead>
                      <tr style={{ backgroundColor: 'var(--bg-app)', borderBottom: '1px solid var(--border)' }}>
                        <th className="text-left px-3 py-2 font-mono text-[9px] uppercase tracking-wider whitespace-nowrap" style={{ color: 'var(--text-muted)' }}>#</th>
                        {previewCols.map(f => (
                          <th key={f.key} className="text-left px-3 py-2 font-mono text-[9px] uppercase tracking-wider whitespace-nowrap" style={{ color: 'var(--text-muted)' }}>{f.label}</th>
                        ))}
                        {selectedFields.size > 6 && (
                          <th className="text-left px-3 py-2 font-mono text-[9px] uppercase tracking-wider whitespace-nowrap" style={{ color: 'var(--text-muted)' }}>+{selectedFields.size - 6} more…</th>
                        )}
                      </tr>
                    </thead>
                    <tbody>
                      {allRows.map((row, i) => (
                        <tr key={i} style={{ borderBottom: '1px solid var(--border)', backgroundColor: i % 2 === 0 ? 'var(--bg-surface)' : 'var(--bg-app)' }}>
                          <td className="px-3 py-2 font-mono text-[9px]" style={{ color: 'var(--text-muted)' }}>{i + 1}</td>
                          {previewCols.map(f => (
                            <td key={f.key} className="px-3 py-2 whitespace-nowrap text-[11px]" style={{ color: 'var(--text-primary)', maxWidth: 150 }}>
                              <span className="block truncate">{row[f.key] || <span style={{ color: 'var(--text-muted)', fontStyle: 'italic' }}>—</span>}</span>
                            </td>
                          ))}
                          {selectedFields.size > 6 && <td className="px-3 py-2 text-[9px]" style={{ color: 'var(--text-muted)' }}>…</td>}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          )}

          {/* ── Step: Done ── */}
          {step === 'done' && importResult && (
            <div className="flex flex-col items-center justify-center gap-6 py-12 text-center">
              <div className="w-16 h-16 rounded-full flex items-center justify-center" style={{ backgroundColor: '#dcfce7' }}>
                <CheckCircle2 size={32} className="text-emerald-600" />
              </div>
              <div>
                <h3 className="font-sans text-lg font-bold" style={{ color: 'var(--text-primary)' }}>Import Successful</h3>
                <p className="font-sans text-xs mt-1" style={{ color: 'var(--text-muted)' }}>{importResult.total} assets processed</p>
              </div>
              <div className="flex gap-6">
                <div className="text-center">
                  <p className="font-sans text-2xl font-black text-emerald-600">{importResult.created}</p>
                  <p className="font-mono text-[9px] uppercase tracking-widest" style={{ color: 'var(--text-muted)' }}>Created</p>
                </div>
                <div className="w-px" style={{ backgroundColor: 'var(--border)' }} />
                <div className="text-center">
                  <p className="font-sans text-2xl font-black" style={{ color: 'var(--accent)' }}>{importResult.updated}</p>
                  <p className="font-mono text-[9px] uppercase tracking-widest" style={{ color: 'var(--text-muted)' }}>Updated</p>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Footer */}
        <div className="flex items-center justify-between px-6 py-4 border-t shrink-0" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
          <p className="font-mono text-[9px]" style={{ color: 'var(--text-muted)' }}>
            {step === 'fields' && `${selectedFields.size} field${selectedFields.size !== 1 ? 's' : ''} selected`}
            {step === 'upload' && 'Supported format: CSV (.csv)'}
            {step === 'preview' && !hasErrors && `${allRows.length} asset${allRows.length !== 1 ? 's' : ''} ready to import`}
            {step === 'preview' && hasErrors && 'Fix validation errors before importing'}
            {step === 'done' && 'Import complete — inventory updated'}
          </p>
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={step === 'done' ? onClose : onClose}
              className="px-4 py-2 rounded-lg text-xs font-bold border transition-colors cursor-pointer"
              style={{ borderColor: 'var(--border)', color: 'var(--text-muted)' }}
            >
              {step === 'done' ? 'Close' : 'Cancel'}
            </button>

            {step === 'fields' && (
              <button
                type="button"
                onClick={() => setStep('upload')}
                disabled={selectedFields.size === 0}
                className="flex items-center gap-2 px-5 py-2 rounded-lg text-xs font-bold cursor-pointer disabled:opacity-50"
                style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
              >
                Next: Upload File →
              </button>
            )}

            {step === 'upload' && (
              <button
                type="button"
                onClick={() => setStep('fields')}
                className="px-4 py-2 rounded-lg text-xs font-bold border cursor-pointer"
                style={{ borderColor: 'var(--border)', color: 'var(--text-primary)', backgroundColor: 'var(--bg-surface)' }}
              >
                ← Back
              </button>
            )}

            {step === 'preview' && !hasErrors && (
              <button
                type="button"
                onClick={handleImport}
                disabled={importing}
                className="flex items-center gap-2 px-5 py-2 rounded-lg text-xs font-bold transition-colors disabled:opacity-60 cursor-pointer"
                style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
              >
                {importing ? <Loader2 size={13} className="animate-spin" /> : <Upload size={13} />}
                {importing ? 'Importing…' : `Import ${allRows.length} Assets`}
              </button>
            )}

            {step === 'preview' && (
              <button
                type="button"
                onClick={() => setStep('upload')}
                className="px-4 py-2 rounded-lg text-xs font-bold border cursor-pointer"
                style={{ borderColor: 'var(--border)', color: 'var(--text-primary)', backgroundColor: 'var(--bg-surface)' }}
              >
                ← Back
              </button>
            )}

            {step === 'done' && (
              <button
                type="button"
                onClick={resetToFields}
                className="px-5 py-2 rounded-lg text-xs font-bold cursor-pointer"
                style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
              >
                Import Another File
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

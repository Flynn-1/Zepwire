import React, { useState } from 'react';
import { X, Download, Check } from 'lucide-react';
import { Asset } from '../types';
import { getOnlineStatus } from '../lib/telemetry';
import { getOsDisplay } from './InventoryView';

interface ExportField {
  key: string;
  label: string;
  getValue: (a: Asset) => string | number;
}

const ALL_EXPORT_FIELDS: ExportField[] = [
  { key: 'hostname',           label: 'Hostname',              getValue: a => a.hostname || a.id },
  { key: 'id',                 label: 'Asset ID',              getValue: a => a.id },
  { key: 'brandModel',         label: 'Brand & Model',         getValue: a => a.brandModel || '' },
  { key: 'serial',             label: 'Serial Number',         getValue: a => a.serial || '' },
  { key: 'category',           label: 'Category',              getValue: a => a.category || '' },
  { key: 'status',             label: 'Status (Online/Offline)', getValue: a => getOnlineStatus(a.lastSeen) },
  { key: 'os',                 label: 'OS Type',               getValue: a => getOsDisplay(a).osType },
  { key: 'group',              label: 'Device Group',          getValue: a => a.group || 'Unassigned' },
  { key: 'assignedTo',         label: 'Assigned To',           getValue: a => a.assignedTo || 'Unassigned' },
  { key: 'department',         label: 'Department',            getValue: a => a.department || '' },
  { key: 'cpu',                label: 'CPU',                   getValue: a => a.cpu || '' },
  { key: 'ram',                label: 'RAM',                   getValue: a => a.ram || '' },
  { key: 'storage',            label: 'Storage',               getValue: a => a.storage || '' },
  { key: 'macAddress',         label: 'MAC Address',           getValue: a => a.macAddress || '' },
  { key: 'cost',               label: 'Cost',                  getValue: a => a.cost ?? '' },
  { key: 'purchaseDate',       label: 'Purchase Date',         getValue: a => a.purchaseDate || '' },
  { key: 'warrantyExpiration', label: 'Warranty Expiration',   getValue: a => a.warrantyExpiration || '' },
  { key: 'notes',              label: 'Notes',                 getValue: a => a.notes || '' },
];

const DEFAULT_SELECTED = new Set([
  'hostname', 'brandModel', 'serial', 'category', 'status', 'os', 'group', 'assignedTo', 'cost'
]);

interface ExportCSVModalProps {
  assets: Asset[];
  onClose: () => void;
}

export default function ExportCSVModal({ assets, onClose }: ExportCSVModalProps) {
  const [selectedFields, setSelectedFields] = useState<Set<string>>(new Set(DEFAULT_SELECTED));

  const toggleField = (key: string) => {
    setSelectedFields(prev => {
      const next = new Set(prev);
      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }
      return next;
    });
  };

  const selectAll = () => setSelectedFields(new Set(ALL_EXPORT_FIELDS.map(f => f.key)));
  const clearAll = () => setSelectedFields(new Set());

  const handleExport = () => {
    const orderedFields = ALL_EXPORT_FIELDS.filter(f => selectedFields.has(f.key));
    if (orderedFields.length === 0 || assets.length === 0) return;

    const headers = orderedFields.map(f => f.label);
    const rows = assets.map(asset =>
      orderedFields.map(f => `"${String(f.getValue(asset) ?? '').replace(/"/g, '""')}"`)
    );

    const csvContent = [headers.join(','), ...rows.map(r => r.join(','))].join('\n');
    const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `zepwire_inventory_${new Date().toISOString().split('T')[0]}.csv`;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
    onClose();
  };

  const selectedCount = selectedFields.size;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4" style={{ backgroundColor: 'rgba(0,0,0,0.5)' }}>
      <div className="relative w-full max-w-lg rounded-2xl shadow-2xl flex flex-col" style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)', maxHeight: '90vh' }}>
        
        {/* Header */}
        <div className="flex items-center justify-between px-6 py-4 border-b shrink-0" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
          <div className="flex items-center gap-3">
            <div className="w-8 h-8 rounded-lg flex items-center justify-center" style={{ backgroundColor: 'var(--accent)' }}>
              <Download size={15} style={{ color: 'var(--accent-fg)' }} />
            </div>
            <div>
              <h2 className="font-sans text-sm font-bold" style={{ color: 'var(--text-primary)' }}>Export CSV</h2>
              <p className="font-mono text-[9px] uppercase tracking-widest" style={{ color: 'var(--text-muted)' }}>Select fields to export</p>
            </div>
          </div>
          <button type="button" onClick={onClose} className="p-1.5 rounded-lg transition-colors cursor-pointer" style={{ color: 'var(--text-muted)' }}>
            <X size={18} />
          </button>
        </div>

        {/* Body */}
        <div className="flex-1 overflow-y-auto p-6">
          {/* Quick actions */}
          <div className="flex items-center justify-between mb-4">
            <p className="font-sans text-xs font-semibold" style={{ color: 'var(--text-primary)' }}>
              {selectedCount} of {ALL_EXPORT_FIELDS.length} fields selected
            </p>
            <div className="flex gap-3">
              <button type="button" onClick={selectAll} className="text-xs font-bold cursor-pointer hover:underline" style={{ color: 'var(--accent)' }}>
                Select All
              </button>
              <button type="button" onClick={clearAll} className="text-xs font-bold cursor-pointer hover:underline" style={{ color: 'var(--text-muted)' }}>
                Clear All
              </button>
            </div>
          </div>

          {/* Field checkboxes */}
          <div className="grid grid-cols-2 gap-2">
            {ALL_EXPORT_FIELDS.map(field => {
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
                  }}
                >
                  <div
                    className="w-4 h-4 rounded flex items-center justify-center shrink-0 transition-all"
                    style={{
                      backgroundColor: isSelected ? 'var(--accent)' : 'transparent',
                      border: `1.5px solid ${isSelected ? 'var(--accent)' : 'var(--border)'}`,
                    }}
                  >
                    {isSelected && <Check size={10} style={{ color: 'var(--accent-fg)' }} strokeWidth={3} />}
                  </div>
                  <span className="font-sans text-xs font-medium leading-tight" style={{ color: isSelected ? 'var(--text-primary)' : 'var(--text-muted)' }}>
                    {field.label}
                  </span>
                </button>
              );
            })}
          </div>
        </div>

        {/* Footer */}
        <div className="flex items-center justify-between px-6 py-4 border-t shrink-0" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
          <p className="font-mono text-[9px]" style={{ color: 'var(--text-muted)' }}>
            {assets.length} device{assets.length !== 1 ? 's' : ''} · {selectedCount} field{selectedCount !== 1 ? 's' : ''}
          </p>
          <div className="flex gap-3">
            <button type="button" onClick={onClose} className="px-4 py-2 rounded-lg text-xs font-bold border cursor-pointer" style={{ borderColor: 'var(--border)', color: 'var(--text-muted)' }}>
              Cancel
            </button>
            <button
              type="button"
              onClick={handleExport}
              disabled={selectedCount === 0}
              className="flex items-center gap-2 px-5 py-2 rounded-lg text-xs font-bold cursor-pointer disabled:opacity-50 transition-opacity"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
            >
              <Download size={13} />
              Export {assets.length} Assets
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}

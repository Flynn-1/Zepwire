/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect } from 'react';
import { 
  Info, 
  Receipt, 
  Save,
  Plus,
  Trash2,
  Edit2,
  X,
  Check,
  ShieldAlert
} from 'lucide-react';
import { Asset, AssetCategory, AssetStatus, TeamMember } from '../types';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';

interface AddAssetViewProps {
  teamMembers: TeamMember[];
  onAddAsset: (newAsset: Omit<Asset, 'specSummary'>) => void;
  onTabChange: (tab: string) => void;
}

export default function AddAssetView({
  teamMembers,
  onAddAsset,
  onTabChange
}: AddAssetViewProps) {
  
  // Categories management
  const [categories, setCategories] = useState<Array<{ id: string; name: string }>>([]);
  const [isManageModalOpen, setIsManageModalOpen] = useState(false);
  const [newCatName, setNewCatName] = useState('');
  const [editingCatId, setEditingCatId] = useState<string | null>(null);
  const [editingCatName, setEditingCatName] = useState('');
  const [deleteTargetId, setDeleteTargetId] = useState<string | null>(null);
  const [deleteTargetName, setDeleteTargetName] = useState('');
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  // Groups management
  const [group, setGroup] = useState<string>('');
  const [groups, setGroups] = useState<Array<{ id: string; name: string }>>([]);
  const [isManageGroupsModalOpen, setIsManageGroupsModalOpen] = useState(false);
  const [newGroupName, setNewGroupName] = useState('');
  const [editingGroupId, setEditingGroupId] = useState<string | null>(null);
  const [editingGroupName, setEditingGroupName] = useState('');
  const [deleteGroupTargetId, setDeleteGroupTargetId] = useState<string | null>(null);
  const [deleteGroupTargetName, setDeleteGroupTargetName] = useState('');

  const fetchCategories = async () => {
    try {
      const data = await api.getCategories();
      setCategories(data);
    } catch (err) {
      console.error('Failed to load categories:', err);
    }
  };

  const fetchGroups = async () => {
    try {
      const [localGrps, orgGrps] = await Promise.all([
        api.getGroups().catch(() => []),
        api.getDeviceGroupsForOrg().catch(() => [])
      ]);
      const combinedMap = new Map<string, { id: string; name: string }>();
      orgGrps.forEach(g => combinedMap.set(g.name, g));
      localGrps.forEach(g => {
        if (!combinedMap.has(g.name)) combinedMap.set(g.name, g);
      });
      setGroups(Array.from(combinedMap.values()));
    } catch (err) {
      console.error('Failed to load groups:', err);
    }
  };

  useEffect(() => {
    fetchCategories();
    fetchGroups();
  }, []);

  const handleAddCategory = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newCatName.trim()) return;
    try {
      await api.addCategory({ name: newCatName.trim() });
      setNewCatName('');
      fetchCategories();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to add category');
    }
  };

  const handleUpdateCategory = async (id: string) => {
    if (!editingCatName.trim()) return;
    try {
      await api.updateCategory(id, { name: editingCatName.trim() });
      setEditingCatId(null);
      setEditingCatName('');
      fetchCategories();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to update category');
    }
  };

  const confirmDeleteCategory = async () => {
    if (!deleteTargetId) return;
    try {
      await api.deleteCategory(deleteTargetId);
      setDeleteTargetId(null);
      setDeleteTargetName('');
      fetchCategories();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to delete category');
    }
  };

  const handleAddGroup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newGroupName.trim()) return;
    try {
      await api.addGroup({ name: newGroupName.trim() });
      setNewGroupName('');
      fetchGroups();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to add group');
    }
  };

  const handleUpdateGroup = async (id: string) => {
    if (!editingGroupName.trim()) return;
    try {
      await api.updateGroup(id, { name: editingGroupName.trim() });
      setEditingGroupId(null);
      setEditingGroupName('');
      fetchGroups();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to update group');
    }
  };

  const confirmDeleteGroup = async () => {
    if (!deleteGroupTargetId) return;
    try {
      await api.deleteGroup(deleteGroupTargetId);
      setDeleteGroupTargetId(null);
      setDeleteGroupTargetName('');
      fetchGroups();
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to delete group');
    }
  };

  // Form fields state
  const [category, setCategory] = useState<string>('');
  const [serial, setSerial] = useState<string>('');
  const [hostname, setHostname] = useState<string>('');
  const [brand, setBrand] = useState<string>('');
  const [model, setModel] = useState<string>('');
  const [registeredAssetId, setRegisteredAssetId] = useState<string | null>(null);

  const handleResetForm = () => {
    setCategory('');
    setSerial('');
    setBrand('');
    setModel('');
    setPurchaseDate('');
    setWarrantyExpiration('');
    setAssignedUserId('');
    setGroup('');
    setHostname('');
    setRegisteredAssetId(null);
  };
  
  // Purchase elements
  const [purchaseDate, setPurchaseDate] = useState<string>('');
  const [warrantyExpiration, setWarrantyExpiration] = useState<string>('');
  
  // Assignment
  const [assignedUserId, setAssignedUserId] = useState<string>('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();

    // Verification guards
    if (!category || !serial.trim() || !brand.trim() || !model.trim() || !hostname.trim()) {
      setErrorMessage('Please fill out all required general fields marked with *');
      return;
    }

    const matchedUser = teamMembers.find(t => t.id === assignedUserId);
    const resolvedStatus: AssetStatus = matchedUser ? 'Assigned' : 'Available';

    // Hostname acts as the unique Asset ID
    const assetId = hostname.toUpperCase().trim();

    // Compile new Asset profile
    onAddAsset({
      id: assetId,
      hostname: assetId,
      brandModel: `${brand} ${model}`,
      serial: serial.toUpperCase().trim(),
      status: resolvedStatus,
      assignedTo: matchedUser ? matchedUser.name : 'Unassigned',
      assignedToAvatar: matchedUser ? matchedUser.avatar : undefined,
      category: (category.charAt(0).toUpperCase() + category.slice(1)) as AssetCategory,
      group: group || undefined,
      cpu: 'N/A',
      ram: 'N/A',
      storage: 'N/A',
      display: 'N/A',
      macAddress: Array.from({length: 6}, () => Math.floor(0 + Math.random()*256).toString(16).toUpperCase().padStart(2, '0')).join(':'),
      purchaseDate: purchaseDate || new Date().toISOString().split('T')[0],
      warrantyExpiration: warrantyExpiration || new Date(Date.now() + 3*365*24*60*60*1000).toISOString().split('T')[0],
      cost: 999.00,
      department: matchedUser ? matchedUser.department : undefined,
      assignedDate: matchedUser ? new Date().toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' }) : '',
      duration: matchedUser ? '0 Months' : ''
    });

    setRegisteredAssetId(assetId);
  };

  return (
    <div className="max-w-4xl mx-auto space-y-6">
      
      {/* Page Header */}
      <div>
        <h2 className="font-sans text-2xl font-bold text-slate-900 tracking-tight mb-2">Register New Asset</h2>
        <p className="font-sans text-xs text-slate-500">
          Enter device details, purchase information, and assignment to register a new asset to the inventory system.
        </p>
      </div>

      <form onSubmit={handleSubmit} className="space-y-6">
        
        {/* General Info Container Card */}
        <div className="bg-white border border-slate-200 rounded-xl overflow-hidden shadow-3xs">
          <div className="px-6 py-4 border-b border-slate-100 bg-slate-50/50">
            <h3 className="font-sans text-xs font-bold text-slate-900 uppercase tracking-wide flex items-center gap-2">
              <Info size={15} className="text-slate-400" />
              <span>General Information</span>
            </h3>
          </div>
          <div className="p-6 grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-6">
            
            {/* Category Select */}
            <div className="space-y-1.5">
              <div className="flex justify-between items-center">
                <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                  Category <span className="text-rose-500">*</span>
                </label>
                <button
                  type="button"
                  onClick={() => setIsManageModalOpen(true)}
                  className="text-[10px] font-bold text-sky-600 hover:text-sky-700 hover:underline transition-colors"
                >
                  Manage
                </button>
              </div>
              <CustomSelect
                value={category}
                options={[
                  { value: '', label: 'Select category...' },
                  ...categories.map(cat => ({ value: cat.name.toLowerCase(), label: cat.name }))
                ]}
                onChange={val => setCategory(val)}
              />
            </div>

            {/* Hostname / Asset ID entry */}
            <div className="space-y-1.5">
              <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                Hostname / Asset ID <span className="text-rose-500">*</span>
              </label>
              <input 
                type="text"
                required
                className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 font-mono text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 focus:border-sky-500 transition-colors"
                placeholder="e.g. WORKSTATION-01"
                value={hostname}
                onChange={(e) => setHostname(e.target.value)}
              />
            </div>

            {/* Serial Number entry */}
            <div className="space-y-1.5">
              <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                Serial Number <span className="text-rose-500">*</span>
              </label>
              <input 
                type="text"
                required
                className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 font-mono text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 focus:border-sky-500 transition-colors"
                placeholder="e.g. SN-8492-AX"
                value={serial}
                onChange={(e) => setSerial(e.target.value)}
              />
            </div>

            {/* Brand Manufacturer entry */}
            <div className="space-y-1.5">
              <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                Brand / Manufacturer <span className="text-rose-500">*</span>
              </label>
              <input 
                type="text"
                required
                className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 font-sans text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 focus:border-sky-500 transition-colors"
                placeholder="e.g. Dell, Lenovo, Apple"
                value={brand}
                onChange={(e) => setBrand(e.target.value)}
              />
            </div>

            {/* Model Name details */}
            <div className="space-y-1.5">
              <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                Model Name <span className="text-rose-500">*</span>
              </label>
              <input 
                type="text"
                required
                className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 font-sans text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 focus:border-sky-500 transition-colors"
                placeholder="e.g. ThinkPad T14 Gen 3"
                value={model}
                onChange={(e) => setModel(e.target.value)}
              />
            </div>

            {/* Group Selection */}
            <div className="space-y-1.5">
              <div className="flex justify-between items-center">
                <label className="block font-mono text-[10px] font-bold text-slate-500 uppercase">
                  Asset Group <span className="text-slate-400 font-normal normal-case">(Optional)</span>
                </label>
                <button
                  type="button"
                  onClick={() => setIsManageGroupsModalOpen(true)}
                  className="text-[10px] font-bold text-sky-600 hover:text-sky-700 hover:underline transition-colors cursor-pointer"
                >
                  Manage
                </button>
              </div>
              <CustomSelect
                value={group}
                options={[
                  { value: '', label: 'Select group...' },
                  ...groups.map(g => ({ value: g.name, label: g.name }))
                ]}
                onChange={val => setGroup(val)}
              />
            </div>

          </div>
        </div>

        {/* Purchase details card */}
        <div className="bg-white border border-slate-200 rounded-xl overflow-hidden shadow-3xs">
          <div className="px-6 py-4 border-b border-slate-100 bg-slate-50/50">
            <h3 className="font-sans text-xs font-bold text-slate-900 uppercase tracking-wide flex items-center gap-2">
              <Receipt size={15} className="text-slate-400" />
              <span>Purchase Details</span>
            </h3>
          </div>
          
          <div className="p-6 space-y-4">
            <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
              {/* Purchase Date */}
              <div className="space-y-1.5">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Purchase Date</label>
                <input 
                  type="date"
                  className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-2.5 py-1.5 font-sans text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 transition-colors"
                  value={purchaseDate}
                  onChange={(e) => setPurchaseDate(e.target.value)}
                />
              </div>
              {/* Warranty date */}
              <div className="space-y-1.5">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Warranty Expiration</label>
                <input 
                  type="date"
                  className="w-full bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-2.5 py-1.5 font-sans text-xs text-slate-900 outline-none focus:ring-1 focus:ring-sky-500 transition-colors"
                  value={warrantyExpiration}
                  onChange={(e) => setWarrantyExpiration(e.target.value)}
                />
              </div>
            </div>
          </div>
        </div>

        {/* Action button triggers bottom */}
        <div className="flex items-center justify-end gap-3 pt-6 border-t border-slate-200">
          <button
            type="button"
            onClick={() => onTabChange('inventory')}
            className="px-4 py-2 text-xs font-bold text-slate-600 hover:bg-slate-100 rounded transition-colors"
          >
            Cancel
          </button>
          <button
            type="submit"
            className="px-5 py-2 rounded bg-slate-950 hover:bg-slate-850 active:bg-black text-white font-sans text-xs font-bold shadow-xs flex items-center gap-1.5 transition-all cursor-pointer"
          >
            <Save size={14} />
            <span>Save Asset</span>
          </button>
        </div>

      </form>

      {isManageModalOpen && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-xl border border-slate-200 max-w-md w-full flex flex-col overflow-hidden animate-in zoom-in-95 duration-200">
            <div className="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h3 className="text-sm font-bold text-slate-900">Manage Asset Categories</h3>
              <button 
                onClick={() => setIsManageModalOpen(false)}
                className="text-slate-400 hover:text-slate-600 p-1 rounded"
              >
                <X size={18} />
              </button>
            </div>
            
            <div className="p-5 flex-1 overflow-y-auto space-y-4">
              {/* Add category form */}
              <form onSubmit={handleAddCategory} className="flex gap-2">
                <input 
                  type="text"
                  required
                  placeholder="New category name..."
                  className="flex-1 bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 text-xs text-slate-900 outline-none focus:ring-1 focus:ring-slate-950 transition-colors"
                  value={newCatName}
                  onChange={(e) => setNewCatName(e.target.value)}
                />
                <button
                  type="submit"
                  className="px-3 py-1.5 bg-slate-950 text-white rounded text-xs font-bold hover:bg-slate-800 transition-colors flex items-center gap-1 cursor-pointer"
                >
                  <Plus size={14} />
                  Add
                </button>
              </form>

              {/* Categories list */}
              <div className="space-y-2 max-h-60 overflow-y-auto">
                {categories.map((cat) => (
                  <div key={cat.id} className="flex items-center justify-between p-2 bg-slate-50 rounded border border-slate-200">
                    {editingCatId === cat.id ? (
                      <div className="flex-1 flex gap-2 mr-2">
                        <input 
                          type="text"
                          className="flex-1 bg-white border border-slate-300 rounded px-2 py-1 text-xs text-slate-900 outline-none"
                          value={editingCatName}
                          onChange={(e) => setEditingCatName(e.target.value)}
                        />
                        <button 
                          onClick={() => handleUpdateCategory(cat.id)}
                          className="p-1 text-emerald-650 hover:bg-emerald-50 rounded cursor-pointer"
                        >
                          <Check size={14} />
                        </button>
                        <button 
                          onClick={() => setEditingCatId(null)}
                          className="p-1 text-slate-450 hover:bg-slate-100 rounded cursor-pointer"
                        >
                          <X size={14} />
                        </button>
                      </div>
                    ) : (
                      <>
                        <span className="text-xs text-slate-850 font-medium">{cat.name}</span>
                        <div className="flex items-center gap-1.5">
                          <button 
                            onClick={() => {
                              setEditingCatId(cat.id);
                              setEditingCatName(cat.name);
                            }}
                            className="p-1 text-slate-500 hover:text-slate-900 hover:bg-slate-100 rounded cursor-pointer"
                          >
                            <Edit2 size={13} />
                          </button>
                          <button 
                            onClick={() => {
                              setDeleteTargetId(cat.id);
                              setDeleteTargetName(cat.name);
                            }}
                            className="p-1 text-slate-500 hover:text-rose-600 hover:bg-rose-50 rounded cursor-pointer"
                          >
                            <Trash2 size={13} />
                          </button>
                        </div>
                      </>
                    )}
                  </div>
                ))}
              </div>
            </div>
          </div>
        </div>
      )}

      {deleteTargetId && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-55 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-2xl border border-slate-200 max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
            <h4 className="text-sm font-bold text-slate-900">Delete Category</h4>
            <p className="text-xs text-slate-500">
              Are you sure you want to permanently delete the category <span className="font-bold text-slate-800">"{deleteTargetName}"</span>? This action cannot be undone.
            </p>
            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => {
                  setDeleteTargetId(null);
                  setDeleteTargetName('');
                }}
                className="px-3.5 py-1.5 border border-slate-200 text-slate-700 hover:bg-slate-50 rounded text-xs font-semibold cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={confirmDeleteCategory}
                className="px-3.5 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Manage Groups Modal */}
      {isManageGroupsModalOpen && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-xl border border-slate-200 max-w-md w-full flex flex-col overflow-hidden animate-in zoom-in-95 duration-200">
            <div className="px-5 py-4 bg-slate-50 border-b border-slate-200 flex items-center justify-between">
              <h3 className="text-sm font-bold text-slate-900">Manage Asset Groups</h3>
              <button 
                onClick={() => setIsManageGroupsModalOpen(false)}
                className="text-slate-400 hover:text-slate-600 p-1 rounded"
              >
                <X size={18} />
              </button>
            </div>
            
            <div className="p-5 flex-1 overflow-y-auto space-y-4">
              <form onSubmit={handleAddGroup} className="flex gap-2">
                <input 
                  type="text"
                  required
                  placeholder="New group name..."
                  className="flex-1 bg-slate-50 hover:bg-white focus:bg-white border border-slate-200 rounded px-3 py-1.5 text-xs text-slate-900 outline-none focus:ring-1 focus:ring-slate-950 transition-colors"
                  value={newGroupName}
                  onChange={(e) => setNewGroupName(e.target.value)}
                />
                <button
                  type="submit"
                  className="px-3 py-1.5 bg-slate-950 text-white rounded text-xs font-bold hover:bg-slate-800 transition-colors flex items-center gap-1 cursor-pointer"
                >
                  <Plus size={14} />
                  Add
                </button>
              </form>

              <div className="space-y-2 max-h-60 overflow-y-auto">
                {groups.map((g) => (
                  <div key={g.id} className="flex items-center justify-between p-2 bg-slate-50 rounded border border-slate-200">
                    {editingGroupId === g.id ? (
                      <div className="flex-1 flex gap-2 mr-2">
                        <input 
                          type="text"
                          className="flex-1 bg-white border border-slate-300 rounded px-2 py-1 text-xs text-slate-900 outline-none"
                          value={editingGroupName}
                          onChange={(e) => setEditingGroupName(e.target.value)}
                        />
                        <button 
                          onClick={() => handleUpdateGroup(g.id)}
                          className="p-1 text-emerald-650 hover:bg-emerald-50 rounded cursor-pointer"
                        >
                          <Check size={14} />
                        </button>
                        <button 
                          onClick={() => setEditingGroupId(null)}
                          className="p-1 text-slate-450 hover:bg-slate-100 rounded cursor-pointer"
                        >
                          <X size={14} />
                        </button>
                      </div>
                    ) : (
                      <>
                        <span className="text-xs text-slate-850 font-medium">{g.name}</span>
                        <div className="flex items-center gap-1.5">
                          <button 
                            onClick={() => {
                              setEditingGroupId(g.id);
                              setEditingGroupName(g.name);
                            }}
                            className="p-1 text-slate-500 hover:text-slate-900 hover:bg-slate-100 rounded cursor-pointer"
                          >
                            <Edit2 size={13} />
                          </button>
                          <button 
                            onClick={() => {
                              setDeleteGroupTargetId(g.id);
                              setDeleteGroupTargetName(g.name);
                            }}
                            className="p-1 text-slate-500 hover:text-rose-600 hover:bg-rose-50 rounded cursor-pointer"
                          >
                            <Trash2 size={13} />
                          </button>
                        </div>
                      </>
                    )}
                  </div>
                ))}
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Delete Group Confirmation Modal */}
      {deleteGroupTargetId && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-55 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-2xl border border-slate-200 max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
            <h4 className="text-sm font-bold text-slate-900">Delete Group</h4>
            <p className="text-xs text-slate-500">
              Are you sure you want to permanently delete the group <span className="font-bold text-slate-800">"{deleteGroupTargetName}"</span>? This action cannot be undone.
            </p>
            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => {
                  setDeleteGroupTargetId(null);
                  setDeleteGroupTargetName('');
                }}
                className="px-3.5 py-1.5 border border-slate-200 text-slate-700 hover:bg-slate-50 rounded text-xs font-semibold cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={confirmDeleteGroup}
                className="px-3.5 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Success Notification Modal */}
      {registeredAssetId && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-2xl border border-slate-200 max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
            <div className="w-12 h-12 rounded-full bg-emerald-50 text-emerald-600 flex items-center justify-center mx-auto">
              <Check size={24} />
            </div>
            <div>
              <h4 className="text-base font-bold text-slate-900">Registration Successful</h4>
              <p className="text-xs text-slate-500 mt-1">
                Asset <span className="font-bold text-slate-800">"{registeredAssetId}"</span> has been successfully registered to the ledger.
              </p>
            </div>
            <div className="flex flex-col gap-2 pt-2">
              <button
                type="button"
                onClick={() => {
                  onTabChange('inventory');
                  handleResetForm();
                }}
                className="w-full py-2 bg-slate-950 text-white rounded text-xs font-bold hover:bg-slate-800 transition-colors cursor-pointer"
              >
                Go to Inventory
              </button>
              <button
                type="button"
                onClick={handleResetForm}
                className="w-full py-2 border border-slate-200 text-slate-700 hover:bg-slate-50 rounded text-xs font-semibold cursor-pointer"
              >
                Register Another Device
              </button>
            </div>
          </div>
        </div>
      )}
      {/* Error Message Modal */}
      {errorMessage && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-55 flex items-center justify-center p-4">
          <div className="bg-white rounded-xl shadow-2xl border border-slate-200 max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
            <div className="w-12 h-12 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center mx-auto">
              <ShieldAlert size={24} />
            </div>
            <div>
              <h4 className="text-base font-bold text-slate-900">Notice</h4>
              <p className="text-xs text-slate-500 mt-1">{errorMessage}</p>
            </div>
            <div className="pt-2">
              <button
                type="button"
                onClick={() => setErrorMessage(null)}
                className="w-full py-2 bg-slate-950 text-white rounded text-xs font-bold hover:bg-slate-800 transition-colors cursor-pointer"
              >
                Dismiss
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}


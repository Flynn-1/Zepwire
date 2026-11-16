import React from 'react';
import { ChevronLeft, ChevronRight } from 'lucide-react';

export interface TablePaginationProps {
  currentPage: number;
  totalItems: number;
  pageSize: number;
  onPageChange: (page: number) => void;
  onPageSizeChange?: (size: number) => void;
  pageSizeOptions?: number[];
  itemLabel?: string;
  singularLabel?: string;
  note?: string;
  disabled?: boolean;
}

export default function TablePagination({
  currentPage,
  totalItems,
  pageSize,
  onPageChange,
  onPageSizeChange,
  pageSizeOptions = [10, 25, 50],
  itemLabel = 'results',
  singularLabel,
  note,
  disabled = false
}: TablePaginationProps) {
  const totalPages = Math.max(1, Math.ceil(totalItems / Math.max(1, pageSize)));
  const safePage = Math.min(Math.max(1, currentPage), totalPages);
  const startItem = totalItems === 0 ? 0 : (safePage - 1) * pageSize + 1;
  const endItem = totalItems === 0 ? 0 : Math.min(safePage * pageSize, totalItems);
  const resolvedSingular =
    singularLabel || (itemLabel.endsWith('s') ? itemLabel.slice(0, -1) : itemLabel);

  return (
    <div className="flex flex-col sm:flex-row items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-surface)] gap-3 text-xs text-[var(--text-muted)] shrink-0">
      {/* Left: Range summary + optional rows-per-page selector */}
      <div className="flex items-center gap-2.5 flex-wrap">
        <span className="tabular-nums">
          {totalItems === 0 ? (
            <>0 {itemLabel}</>
          ) : (
            <>
              Showing{' '}
              <span className="font-medium text-[var(--text-primary)]">
                {startItem}–{endItem}
              </span>{' '}
              of{' '}
              <span className="font-medium text-[var(--text-primary)]">
                {totalItems.toLocaleString()}
              </span>{' '}
              {totalItems === 1 ? resolvedSingular : itemLabel}
            </>
          )}
        </span>

        {note && (
          <>
            <span className="text-[var(--border-hover)] select-none">·</span>
            <span className="text-[11px] text-[var(--text-muted)]">{note}</span>
          </>
        )}

        {onPageSizeChange && pageSizeOptions.length > 0 && (
          <>
            <span className="text-[var(--border-hover)] select-none">·</span>
            <div className="flex items-center gap-1.5">
              <span>Rows</span>
              <div className="inline-flex items-center p-0.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                {pageSizeOptions.map(size => {
                  const isActive = pageSize === size;
                  return (
                    <button
                      key={size}
                      type="button"
                      disabled={disabled}
                      onClick={() => {
                        onPageSizeChange(size);
                        onPageChange(1);
                      }}
                      className={`h-6 px-2 rounded-md text-[11px] font-medium tabular-nums transition-colors cursor-pointer disabled:opacity-40 ${
                        isActive
                          ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] border border-[var(--border-hover)] shadow-2xs'
                          : 'border border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {size}
                    </button>
                  );
                })}
              </div>
            </div>
          </>
        )}
      </div>

      {/* Right: Page indicator + Navigation buttons */}
      <div className="flex items-center gap-1.5 select-none">
        <span className="tabular-nums mr-1.5 hidden sm:inline">
          Page <span className="font-medium text-[var(--text-primary)]">{safePage}</span> of{' '}
          <span className="font-medium text-[var(--text-primary)]">{totalPages}</span>
        </span>

        <button
          onClick={() => onPageChange(Math.max(1, safePage - 1))}
          disabled={disabled || safePage <= 1}
          className="h-7 w-7 flex items-center justify-center rounded-md border border-[var(--border)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] hover:border-[var(--border-hover)] text-[var(--text-primary)] transition-colors disabled:opacity-35 disabled:pointer-events-none cursor-pointer"
          type="button"
          title="Previous page"
        >
          <ChevronLeft size={14} strokeWidth={1.5} />
        </button>

        {Array.from({ length: totalPages }).map((_, i) => {
          const pageIdx = i + 1;
          const isFirstOrLast = pageIdx === 1 || pageIdx === totalPages;
          const isNearSelected = Math.abs(pageIdx - safePage) <= 1;

          if (!isFirstOrLast && !isNearSelected) {
            if (pageIdx === 2 || pageIdx === totalPages - 1) {
              return (
                <span key={pageIdx} className="text-[var(--text-muted)] px-1 text-xs">
                  …
                </span>
              );
            }
            return null;
          }

          const isCurrent = safePage === pageIdx;
          return (
            <button
              key={pageIdx}
              onClick={() => onPageChange(pageIdx)}
              disabled={disabled}
              className={`h-7 min-w-[28px] px-2 flex items-center justify-center text-xs font-medium tabular-nums rounded-md transition-colors cursor-pointer disabled:opacity-40 ${
                isCurrent
                  ? 'bg-[var(--sidebar-active-bg)] text-[var(--text-primary)] border border-[var(--border-hover)] font-semibold shadow-2xs'
                  : 'border border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
              }`}
              type="button"
            >
              {pageIdx}
            </button>
          );
        })}

        <button
          onClick={() => onPageChange(Math.min(totalPages, safePage + 1))}
          disabled={disabled || safePage >= totalPages}
          className="h-7 w-7 flex items-center justify-center rounded-md border border-[var(--border)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] hover:border-[var(--border-hover)] text-[var(--text-primary)] transition-colors disabled:opacity-35 disabled:pointer-events-none cursor-pointer"
          type="button"
          title="Next page"
        >
          <ChevronRight size={14} strokeWidth={1.5} />
        </button>
      </div>
    </div>
  );
}

/**
 * ME-10 · useVirtualScroll — lightweight virtual scrolling hook
 *
 * Renders only the visible rows in a fixed-height scrollable container, plus
 * an overscan buffer above and below to prevent blank flashes during fast
 * scrolling. No external dependency required.
 *
 * Usage:
 *   const { containerProps, innerProps, virtualItems, totalHeight } =
 *     useVirtualScroll({ items: filteredAssets, rowHeight: 52, containerHeight: 520, overscan: 5 });
 *
 *   return (
 *     <div {...containerProps}>
 *       <div {...innerProps}>
 *         {virtualItems.map(({ item, index, offsetTop }) => (
 *           <div key={item.id} style={{ position: 'absolute', top: offsetTop, height: ROW_HEIGHT, width: '100%' }}>
 *             <MyRow item={item} />
 *           </div>
 *         ))}
 *       </div>
 *     </div>
 *   );
 */

import { useRef, useState, useCallback, useEffect } from 'react';

export interface VirtualScrollOptions<T> {
  /** Full sorted/filtered list of items. */
  items: T[];
  /** Fixed height of each row in pixels. */
  rowHeight: number;
  /** Height of the scrollable container in pixels. */
  containerHeight: number;
  /** Number of extra rows to render above and below the visible area. */
  overscan?: number;
}

export interface VirtualItem<T> {
  item: T;
  index: number;
  offsetTop: number;
}

export interface VirtualScrollResult<T> {
  /** Spread onto the outer scrollable <div>. */
  containerProps: {
    ref: React.RefObject<HTMLDivElement | null>;
    style: React.CSSProperties;
    onScroll: (e: React.UIEvent<HTMLDivElement>) => void;
  };
  /** Spread onto the inner positioning <div>. */
  innerProps: {
    style: React.CSSProperties;
  };
  /** Only the items that should be rendered (with positioning info). */
  virtualItems: VirtualItem<T>[];
  /** Total scrollable height of the inner div. */
  totalHeight: number;
  /** Current scroll offset (useful for scroll-restoration). */
  scrollTop: number;
}

export function useVirtualScroll<T>({
  items,
  rowHeight,
  containerHeight,
  overscan = 5,
}: VirtualScrollOptions<T>): VirtualScrollResult<T> {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const [scrollTop, setScrollTop] = useState(0);

  const handleScroll = useCallback((e: React.UIEvent<HTMLDivElement>) => {
    setScrollTop((e.currentTarget as HTMLDivElement).scrollTop);
  }, []);

  const totalHeight = items.length * rowHeight;

  const startIndex = Math.max(0, Math.floor(scrollTop / rowHeight) - overscan);
  const visibleCount = Math.ceil(containerHeight / rowHeight);
  const endIndex = Math.min(items.length - 1, startIndex + visibleCount + overscan * 2);

  const virtualItems: VirtualItem<T>[] = [];
  for (let i = startIndex; i <= endIndex; i++) {
    virtualItems.push({
      item: items[i],
      index: i,
      offsetTop: i * rowHeight,
    });
  }

  // Reset scroll to top when the item list changes (e.g. filter change)
  const prevItemCount = useRef(items.length);
  useEffect(() => {
    if (prevItemCount.current !== items.length) {
      if (containerRef.current) {
        containerRef.current.scrollTop = 0;
      }
      setScrollTop(0);
      prevItemCount.current = items.length;
    }
  }, [items.length]);

  return {
    containerProps: {
      ref: containerRef,
      style: {
        height: containerHeight,
        overflowY: 'auto',
        position: 'relative',
      },
      onScroll: handleScroll,
    },
    innerProps: {
      style: {
        height: totalHeight,
        position: 'relative',
      },
    },
    virtualItems,
    totalHeight,
    scrollTop,
  };
}

export default useVirtualScroll;

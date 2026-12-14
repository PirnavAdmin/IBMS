import { useId } from 'react';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import ChevronLeft from '@mui/icons-material/ChevronLeft';
import ChevronRight from '@mui/icons-material/ChevronRight';
import './WorkspacePagination.css';

const PAGE_SIZE_OPTIONS = [5, 10, 20, 50];

/** Shared pagination footer used throughout the workspace. Page numbers are 1-based. */
export function WorkspacePagination({
  page,
  pageSize,
  totalCount,
  onPageChange,
  onPageSizeChange,
  itemLabel = 'records',
  disabled = false,
  disabledPageHint,
  hideSinglePageControls = false,
  className = '',
}) {
  const pageSizeLabelId = useId();
  const safeTotal = Math.max(0, Number(totalCount) || 0);
  const safeSize = Math.max(1, Number(pageSize) || 1);
  const pageCount = Math.max(1, Math.ceil(safeTotal / safeSize));
  const currentPage = Math.min(Math.max(1, Number(page) || 1), pageCount);
  const first = safeTotal ? (currentPage - 1) * safeSize + 1 : 0;
  const last = safeTotal ? Math.min(currentPage * safeSize, safeTotal) : 0;
  const pageGroupStart = Math.floor((currentPage - 1) / 3) * 3 + 1;
  const visiblePages = Array.from({ length: Math.min(3, pageCount - pageGroupStart + 1) }, (_, index) => pageGroupStart + index);

  return (
    <footer className={`workspace-pagination ${className}`.trim()}>
      <span className="workspace-pagination-range" role="status">
        Showing {first}–{last} of {safeTotal} {itemLabel}
      </span>
      {pageCount <= 1 && disabledPageHint && <span className="workspace-pagination-hint">{disabledPageHint}</span>}
      {!(hideSinglePageControls && pageCount <= 1) && <div className="workspace-pagination-controls">
        <div className="workspace-pagination-size-field">
          <span id={pageSizeLabelId}>Rows per page</span>
          <TextField
            select
            size="small"
            value={safeSize}
            disabled={disabled}
            onChange={(event) => onPageSizeChange(Number(event.target.value))}
            className="workspace-pagination-size"
            SelectProps={{
              labelId: pageSizeLabelId,
              MenuProps: {
                anchorOrigin: { vertical: 'top', horizontal: 'left' },
                transformOrigin: { vertical: 'bottom', horizontal: 'left' },
                PaperProps: { className: 'workspace-pagination-menu' },
              },
            }}
          >
            {PAGE_SIZE_OPTIONS.map((size) => (
              <MenuItem key={size} value={size}>{size}</MenuItem>
            ))}
          </TextField>
        </div>
        <nav className="workspace-pagination-pages" aria-label={`${itemLabel} pages`}>
          <button type="button" className="workspace-pagination-arrow" aria-label="Previous page" title="Previous page"
            disabled={disabled || currentPage <= 1} onClick={() => onPageChange(Math.max(1, currentPage - 1))}>
            <ChevronLeft fontSize="small" aria-hidden="true" />
          </button>
          {visiblePages.map(pageNumber => (
            <button key={pageNumber} type="button" className={`workspace-pagination-page${currentPage === pageNumber ? ' is-active' : ''}`}
              aria-label={`Page ${pageNumber}`} aria-current={currentPage === pageNumber ? 'page' : undefined}
              disabled={disabled || currentPage === pageNumber} onClick={() => onPageChange(pageNumber)}>
              {pageNumber}
            </button>
          ))}
          <button type="button" className="workspace-pagination-arrow" aria-label="Next page" title="Next page"
            disabled={disabled || currentPage >= pageCount} onClick={() => onPageChange(Math.min(pageCount, currentPage + 1))}>
            <ChevronRight fontSize="small" aria-hidden="true" />
          </button>
        </nav>
      </div>}
    </footer>
  );
}

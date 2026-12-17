import { Button } from "@fluentui/react-components";
import { texts } from "./texts";

/** Rows per page of a list. */
// SDS-UI-16 — 100 rows per page
export const pageSize = 100;

/** Last page index of a list with the given count of rows. */
export const lastPage = (count: number): number => Math.max(0, Math.ceil(count / pageSize) - 1);

/** Rows of one page. */
export const pageOf = <T,>(items: readonly T[], page: number): T[] =>
  items.slice(page * pageSize, (page + 1) * pageSize);

/** Props of {@link Pager}. */
export interface PagerProps {
  page: number;
  count: number;
  onPage: (page: number) => void;
}

/** Previous and next buttons of a list paged in the browser. */
// SDS-UI-16 — Previous and next Fluent Buttons
export function Pager({ page, count, onPage }: PagerProps) {
  return (
    <div>
      <Button disabled={page <= 0} onClick={() => onPage(page - 1)}>
        {texts.previousPage}
      </Button>
      <Button disabled={page >= lastPage(count)} onClick={() => onPage(page + 1)}>
        {texts.nextPage}
      </Button>
    </div>
  );
}

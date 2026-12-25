import { makeStyles, Subtitle1, Tab, TabList, tokens } from "@fluentui/react-components";
import { Outlet, useLocation, useNavigate } from "react-router";
import { texts } from "./texts";

const useStyles = makeStyles({
  header: {
    display: "flex",
    alignItems: "center",
    gap: tokens.spacingHorizontalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
    paddingBlock: tokens.spacingVerticalS,
    backgroundColor: tokens.colorNeutralBackground2,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  content: {
    maxWidth: "1200px",
    paddingBlock: tokens.spacingVerticalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
  },
});

/** Value of the tab that matches the path, or null for none. */
// SDS-PUI-25, SDS-PUI-28 — Tab of the path, Moulding for /moulding and below
function selectedTab(pathname: string): string | null {
  if (pathname === "/moulding" || pathname.startsWith("/moulding/")) {
    return "/moulding";
  }
  return pathname === "/" || pathname === "/tag-watch" ? pathname : null;
}

/** Header bar with the tabs, and the current screen below it. */
// SDS-PUI-07 — Header bar with title and tabs above the Outlet
export function AppShell() {
  const styles = useStyles();
  const { pathname } = useLocation();
  const navigate = useNavigate();

  return (
    <>
      <header className={styles.header}>
        <Subtitle1>{texts.appTitle}</Subtitle1>
        {
          // SDS-PUI-25, SDS-JOB-64 — Tab of the path selected, navigate on selection
          <TabList selectedValue={selectedTab(pathname)} onTabSelect={(_, data) => void navigate(String(data.value))}>
            {
              // SDS-PUI-07, SDS-JOB-63 — Tabs Jobs, Tag watch, and Moulding
              <>
                <Tab value="/">{texts.tabs.jobs}</Tab>
                <Tab value="/tag-watch">{texts.tabs.tagWatch}</Tab>
                <Tab value="/moulding">{texts.tabs.moulding}</Tab>
              </>
            }
          </TabList>
        }
      </header>
      <main className={styles.content}>
        <Outlet />
      </main>
    </>
  );
}

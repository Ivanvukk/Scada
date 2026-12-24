import { makeStyles, Subtitle1, Tab, TabList, tokens } from "@fluentui/react-components";
import { Outlet, useLocation, useNavigate } from "react-router";
import { texts } from "./texts";

// SDS-UI-92 — Styles only from makeStyles and Fluent tokens
const useStyles = makeStyles({
  // SDS-UI-63 — Neutral header background with a bottom border
  header: {
    display: "flex",
    alignItems: "center",
    gap: tokens.spacingHorizontalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
    paddingBlock: tokens.spacingVerticalS,
    backgroundColor: tokens.colorNeutralBackground2,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  // SDS-UI-64 — Left-aligned content, at most 1200 px wide
  content: {
    maxWidth: "1200px",
    paddingBlock: tokens.spacingVerticalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
  },
});

/** Value of a tab, which is also the first path segment it opens. */
// SDS-JOB-64 — Tab names with jobs
type TabName = "devices" | "tags" | "jobs";

const isUnder = (pathname: string, root: string): boolean => pathname === root || pathname.startsWith(`${root}/`);

// SDS-UI-61 — Tab of the current path
function selectedTab(pathname: string): TabName | null {
  if (isUnder(pathname, "/devices")) {
    return "devices";
  }
  if (isUnder(pathname, "/tags")) {
    return "tags";
  }
  // SDS-JOB-64 — Jobs tab for paths under /jobs
  if (isUnder(pathname, "/jobs")) {
    return "jobs";
  }
  return null;
}

/** Header bar with the tabs, and the current screen below it. */
// SDS-UI-59 — Layout route around all screens
export function AppShell() {
  const styles = useStyles();
  const navigate = useNavigate();
  const { pathname } = useLocation();

  return (
    <>
      {
        // SDS-UI-60 — Application title and Devices and Tags tabs
        <header className={styles.header}>
          <Subtitle1>{texts.appTitle}</Subtitle1>
          <TabList
            selectedValue={selectedTab(pathname)}
            // SDS-UI-62 — Selecting a tab opens its list
            onTabSelect={(_, data) => navigate(`/${data.value as TabName}`)}
          >
            <Tab value="devices">{texts.tabs.devices}</Tab>
            <Tab value="tags">{texts.tabs.tags}</Tab>
            {
              // SDS-JOB-63 — Jobs tab after the last tab
              <Tab value="jobs">{texts.tabs.jobs}</Tab>
            }
          </TabList>
        </header>
      }
      <main className={styles.content}>
        <Outlet />
      </main>
    </>
  );
}

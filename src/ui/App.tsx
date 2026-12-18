import { useEffect, useRef, useState } from "react";
import { DesignerPage } from "./DesignerPage";
import { HelpPage } from "./HelpPage";
import { HomePage } from "./HomePage";
import { MockPanel } from "./MockPanel";
import { ModulesPage } from "./ModulesPage";
import { ProfilesPage } from "./ProfilesPage";
import { SettingsPage } from "./SettingsPage";
import { useHub } from "./useHub";

const PAGES = [
  { id: "home", label: "Home" },
  { id: "modules", label: "Modules" },
  { id: "designer", label: "Controller designer" },
  { id: "settings", label: "Settings" },
  { id: "profiles", label: "Profiles" },
  { id: "help", label: "Help" },
] as const;
type PageId = (typeof PAGES)[number]["id"];

export function App() {
  const [state, hub] = useHub();
  const [page, setPage] = useState<PageId>("home");
  const heading = useRef<HTMLHeadingElement>(null);
  const shownPage = useRef<PageId>(page);
  const { settings } = state.profile;

  // Theme and text size apply to the whole page.
  useEffect(() => {
    document.documentElement.dataset.theme = settings.theme;
    document.documentElement.style.setProperty("--text-scale", String(settings.textSize / 100));
  }, [settings.theme, settings.textSize]);

  // Alt+S starts and stops from anywhere.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.altKey && !e.ctrlKey && !e.metaKey && e.key.toLowerCase() === "s") {
        e.preventDefault();
        hub.toggleRunning();
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [hub]);

  // Moving to another page puts focus on its heading, so a screen reader reads where you are.
  useEffect(() => {
    if (shownPage.current === page) return;
    shownPage.current = page;
    heading.current?.focus();
  }, [page]);

  const label = PAGES.find((p) => p.id === page)!.label;
  // Alternate an invisible character so the same message twice is still announced.
  const status = state.status.text + (state.status.n % 2 ? "\u200b" : "");

  return (
    <div className="shell">
      <a className="skip-link" href="#main">
        Skip to content
      </a>
      <header className="topbar">
        <h1>Overjoyed Play Hub</h1>
        <label>
          Layout
          <select value={state.layoutId ?? ""} onChange={(e) => hub.selectLayout(e.target.value)} disabled={!state.ready}>
            {state.layouts.map((l) => (
              <option key={l.id} value={l.id}>
                {l.layout.name}
                {l.isUser && l.hasSample ? " (changed)" : ""}
              </option>
            ))}
          </select>
        </label>
        <button className="primary" onClick={() => hub.toggleRunning()} aria-keyshortcuts="Alt+S" disabled={!state.ready}>
          {state.running ? "Stop" : "Start"}
        </button>
        <p className="status" role="status" aria-live="polite">
          {status}
        </p>
      </header>

      <nav className="side" aria-label="Hub">
        <ul>
          {PAGES.map((p) => (
            <li key={p.id}>
              <button aria-current={page === p.id ? "page" : undefined} onClick={() => setPage(p.id)}>
                {p.label}
              </button>
            </li>
          ))}
        </ul>
      </nav>

      <main id="main">
        <h2 ref={heading} tabIndex={-1}>
          {label}
        </h2>
        {!state.ready ? (
          <p>Loading…</p>
        ) : page === "home" ? (
          <HomePage onOpen={setPage} />
        ) : page === "modules" ? (
          <ModulesPage />
        ) : page === "designer" ? (
          <DesignerPage />
        ) : page === "settings" ? (
          <SettingsPage />
        ) : page === "profiles" ? (
          <ProfilesPage />
        ) : (
          <HelpPage />
        )}
      </main>

      {hub.mock && <MockPanel mock={hub.mock} />}
    </div>
  );
}

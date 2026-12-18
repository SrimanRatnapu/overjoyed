import { useState, type ChangeEvent } from "react";
import { useHub } from "./useHub";

export function ProfilesPage() {
  const [state, hub] = useHub();
  const [newName, setNewName] = useState("");
  const [rename, setRename] = useState(state.profile.name);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const onFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (file) await hub.importProfile(await file.text());
  };

  const importFromHost = async () => {
    try {
      const content = await hub.openFileFromHost();
      if (content !== null) await hub.importProfile(content);
    } catch (err) {
      hub.say(`Import failed: ${err instanceof Error ? err.message : String(err)}`);
    }
  };

  return (
    <>
      <p className="help">A profile is one player's settings, inputs and layouts. Several players can share this computer.</p>

      <fieldset>
        <legend>Current profile</legend>
        <div className="field">
          <label htmlFor="profile-pick">Player</label>
          <select
            id="profile-pick"
            value={state.profile.id}
            onChange={(e) => {
              setConfirmDelete(false);
              void hub.switchProfile(e.target.value).then(() => setRename(hub.getState().profile.name));
            }}
          >
            {state.profiles.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </div>
        <form
          className="row"
          onSubmit={(e) => {
            e.preventDefault();
            void hub.renameProfile(rename);
          }}
        >
          <label htmlFor="profile-rename">Name</label>
          <input id="profile-rename" type="text" value={rename} maxLength={60} onChange={(e) => setRename(e.target.value)} />
          <button type="submit">Rename</button>
        </form>
        <div className="row">
          {!confirmDelete ? (
            <button className="danger" onClick={() => setConfirmDelete(true)} disabled={state.profiles.length <= 1}>
              Delete profile…
            </button>
          ) : (
            <>
              <span>Delete {state.profile.name} and its layouts?</span>
              <button
                className="danger"
                autoFocus
                onClick={() => {
                  setConfirmDelete(false);
                  void hub.deleteProfile().then(() => setRename(hub.getState().profile.name));
                }}
              >
                Yes, delete
              </button>
              <button onClick={() => setConfirmDelete(false)}>Keep it</button>
            </>
          )}
        </div>
      </fieldset>

      <fieldset>
        <legend>New profile</legend>
        <form
          className="row"
          onSubmit={(e) => {
            e.preventDefault();
            if (!newName.trim()) return;
            void hub.createProfile(newName).then(() => setRename(hub.getState().profile.name));
            setNewName("");
          }}
        >
          <label htmlFor="profile-new">Name</label>
          <input id="profile-new" type="text" value={newName} maxLength={60} onChange={(e) => setNewName(e.target.value)} />
          <button type="submit" disabled={!newName.trim()}>
            Create
          </button>
        </form>
      </fieldset>

      <fieldset>
        <legend>Move a profile to another computer</legend>
        <div className="row">
          <button onClick={() => void hub.exportProfile()}>Export {state.profile.name}…</button>
        </div>
        <div className="field">
          {state.bridgeKind === "mock" ? (
            <>
              <label htmlFor="profile-import">Import a profile file</label>
              <input id="profile-import" type="file" accept=".json,application/json" onChange={(e) => void onFile(e)} />
            </>
          ) : (
            <button onClick={() => void importFromHost()}>Import a profile…</button>
          )}
          <p className="help">An imported profile is added as a new player; nothing is replaced. A damaged file changes nothing.</p>
        </div>
      </fieldset>
    </>
  );
}

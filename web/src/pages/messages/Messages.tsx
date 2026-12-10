import { useCallback, useEffect, useMemo, useRef, useState, type DragEvent, type KeyboardEvent } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, ApiError, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { Face } from "../../components/Face";
import { useTabTitle } from "../../lib/tabsContext";
import { fmtSize } from "../../lib/files";
import { saveToComputer } from "../../lib/save";
import { dayLabel, EMOJI, groupsWith, insertAt, isImage, listTime, onlyEmoji, QUICK_REACTIONS, timeShort, type Attachment, type ConvDetail, type ConvRow, type Msg, type Person } from "../../lib/messages";
import { Hero } from "../../components/Hero";
import { Modal } from "../../components/Modal";
import { FolderPicker } from "../../components/FolderPicker";
import { fmtDate } from "../admin/AdminFrame";
import { Loading } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

export const UNREAD_EVENT = "torqd:unread";
const ping = () => window.dispatchEvent(new Event(UNREAD_EVENT));

export function Messages() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [convs, setConvs] = useState<ConvRow[] | null>(null);
  const [filter, setFilter] = useState("");
  const [error, setError] = useState("");
  const [starting, setStarting] = useState<"direct" | "group" | null>(null);

  const loadList = useCallback(() => api<ConvRow[]>("/api/messages/conversations").then(setConvs).catch((e) => setError(e.message)), []);
  useEffect(() => { loadList(); const t = setInterval(loadList, 8000); return () => clearInterval(t); }, [loadList]);
  const shown = useMemo(() => (convs ?? []).filter((c) => !filter.trim() || `${c.name} ${c.members.join(" ")} ${c.preview}`.toLowerCase().includes(filter.trim().toLowerCase())), [convs, filter]);
  const unreadTotal = (convs ?? []).reduce((a, c) => a + c.unread, 0);

  return (
    <>
      <Hero compact title="Messages" kicker={unreadTotal > 0 ? `${unreadTotal} unread` : "Direct messages and groups · files keep their exact names"}
        actions={<>
          <button className="btn primary" onClick={() => setStarting("direct")}>+ New message</button>
          {can("messages.groups") && <button className="btn" onClick={() => setStarting("group")}>+ New group</button>}
        </>} />
      <section className={`msg-wrap${id ? " has-open" : ""}`}>
        {error && <div className="error" onClick={() => setError("")}>{error}</div>}
        <aside className="msg-list">
          <input className="pm-search" type="search" placeholder="Find a conversation" value={filter} onChange={(e) => setFilter(e.target.value)} />
          {convs && convs.length === 0 && <EmptyState icon="chat" title="No conversations yet" hint="Start one with + New message. Emojis welcome." />}
          {shown.map((c) => (
            <button key={c.id} className={`conv-row${c.id === id ? " on" : ""}${c.unread > 0 ? " unread" : ""}`} onClick={() => navigate(`/messages/${c.id}`)}>
              <span className={`avatar${c.kind === "group" ? " group" : ""}`}>{c.kind === "group" ? "#" : <Face id={c.peerId} name={c.name} />}</span>
              <span className="conv-main">
                <span className="conv-top"><b>{c.name}</b><small>{listTime(c.lastAt)}</small></span>
                <span className="conv-prev">{c.lastFrom && <i>{c.lastFrom}: </i>}{c.preview || (c.kind === "group" ? `${c.members.length + 1} people` : "No messages yet")}</span>
              </span>
              {c.unread > 0 && <span className="unread-badge" aria-label={`${c.unread} unread`}>{c.unread > 99 ? "99+" : c.unread}</span>}
            </button>
          ))}
        </aside>
        {id ? <Thread key={id} id={id} onChanged={loadList} onGone={() => { loadList(); navigate("/messages"); }} />
          : <div className="msg-pane msg-blank"><div><b>Pick a conversation</b><span>or start a new one. Only the people in a conversation can see it and its files.</span></div></div>}
      </section>
      {starting && <StartDialog kind={starting} onClose={() => setStarting(null)} onStarted={(cid) => { setStarting(null); loadList(); navigate(`/messages/${cid}`); }} />}
    </>
  );
}

function StartDialog({ kind, onClose, onStarted }: { kind: "direct" | "group"; onClose: () => void; onStarted: (id: string) => void }) {
  const [people, setPeople] = useState<Person[]>([]);
  const [q, setQ] = useState("");
  const [picked, setPicked] = useState<string[]>([]);
  const [name, setName] = useState("");
  const [error, setError] = useState("");
  useEffect(() => { api<Person[]>("/api/messages/people").then(setPeople).catch((e) => setError(e.message)); }, []);
  const list = people.filter((p) => p.displayName.toLowerCase().includes(q.trim().toLowerCase()));
  const go = async (userId?: string) => {
    try {
      const r = kind === "direct" ? await api<{ id: string }>("/api/messages/direct", { method: "POST", body: { userId } })
        : await api<{ id: string }>("/api/messages/groups", { method: "POST", body: { name, memberIds: picked } });
      onStarted(r.id);
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title={kind === "direct" ? "New message" : "New group"} onClose={onClose}
      actions={kind === "group" && <button className="rb primary" disabled={!name.trim()} onClick={() => go()}>Start group</button>}>
      {error && <div className="error">{error}</div>}
      {kind === "group" && <label className="fields-inline">Group name<input autoFocus value={name} onChange={(e) => setName(e.target.value)} /></label>}
      <input className="pm-search" type="search" placeholder="Find a person" value={q} onChange={(e) => setQ(e.target.value)} autoFocus={kind === "direct"} />
      <div className="pick-list">
        {list.length === 0 && <div className="muted">Nobody else can use messages yet. An Admin turns it on per role.</div>}
        {list.map((p) => kind === "direct"
          ? <button key={p.id} className="pick-row person" onClick={() => go(p.id)}><span className="avatar sm"><Face id={p.id} name={p.displayName} /></span><span>{p.displayName}</span><small>Message</small></button>
          : <label key={p.id} className={`pick-row person${picked.includes(p.id) ? " on" : ""}`}><input type="checkbox" checked={picked.includes(p.id)} onChange={(e) => setPicked(e.target.checked ? [...picked, p.id] : picked.filter((x) => x !== p.id))} /><span>{p.displayName}</span><small>{picked.includes(p.id) ? "In the group" : ""}</small></label>)}
      </div>
      {kind === "group" && <p className="hint">You'll own the group. You can add or remove people later; anyone can leave.</p>}
    </Modal>
  );
}

function Thread({ id, onChanged, onGone }: { id: string; onChanged: () => void; onGone: () => void }) {
  const { can, state } = useAuth();
  const meId = state.status === "signedIn" ? state.me.id : "";
  const [conv, setConv] = useState<ConvDetail | null>(null);
  const [msgs, setMsgs] = useState<Msg[]>([]);
  const [more, setMore] = useState(false);
  const [error, setError] = useState("");
  const [text, setText] = useState("");
  const [files, setFiles] = useState<File[]>([]);
  const [sending, setSending] = useState(false);
  const [tray, setTray] = useState(false);
  const [dragging, setDragging] = useState(false);
  const [editing, setEditing] = useState<{ id: string; body: string } | null>(null);
  const [panel, setPanel] = useState<"files" | "people" | null>(null);
  const [reactFor, setReactFor] = useState<string | null>(null);
  const [saving, setSaving] = useState<Attachment | null>(null);
  const [note, setNote] = useState("");
  const box = useRef<HTMLTextAreaElement>(null);
  const scroller = useRef<HTMLDivElement>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const lastSeen = useRef<string>("");
  useTabTitle(conv?.name);

  const loadConv = useCallback(() => api<ConvDetail>(`/api/messages/conversations/${id}`).then(setConv).catch((e) => { if (e instanceof ApiError && e.status === 404) onGone(); else setError(e.message); }), [id, onGone]);
  const loadMsgs = useCallback(async () => {
    try {
      const r = await api<{ more: boolean; messages: Msg[] }>(`/api/messages/conversations/${id}/messages?take=150`);
      setMsgs((old) => (JSON.stringify(old) === JSON.stringify(r.messages) ? old : r.messages));
      setMore(r.more);
      const newest = r.messages[r.messages.length - 1]?.id ?? "";
      if (newest !== lastSeen.current && document.visibilityState === "visible") {
        lastSeen.current = newest;
        await api(`/api/messages/conversations/${id}/read`, { method: "POST" });
        ping(); onChanged();
      }
    } catch (e) { if (e instanceof ApiError && e.status === 404) onGone(); else setError((e as Error).message); }
  }, [id, onChanged, onGone]);
  useEffect(() => { loadConv(); loadMsgs(); const t = setInterval(loadMsgs, 4000); return () => clearInterval(t); }, [loadConv, loadMsgs]);
  const newestId = msgs[msgs.length - 1]?.id;
  useEffect(() => { const el = scroller.current; if (el) el.scrollTop = el.scrollHeight; }, [newestId]);

  const older = async () => {
    const first = msgs[0]; if (!first) return;
    const r = await api<{ more: boolean; messages: Msg[] }>(`/api/messages/conversations/${id}/messages?take=150&before=${encodeURIComponent(first.createdAt)}`);
    setMsgs([...r.messages, ...msgs]); setMore(r.more);
  };
  const send = async () => {
    if (sending || (!text.trim() && files.length === 0)) return;
    setSending(true);
    const form = new FormData();
    form.append("body", text);
    files.forEach((f) => form.append("file", f, f.name));
    try { await upload(`/api/messages/conversations/${id}/messages`, form); setText(""); setFiles([]); setTray(false); await loadMsgs(); loadConv(); onChanged(); setError(""); }
    catch (e) { setError((e as Error).message); }
    finally { setSending(false); box.current?.focus(); }
  };
  const onKey = (e: KeyboardEvent<HTMLTextAreaElement>) => { if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); send(); } };
  const addEmoji = (em: string) => {
    const el = box.current; const r = insertAt(text, el?.selectionStart ?? text.length, el?.selectionEnd ?? text.length, em);
    setText(r.value);
    requestAnimationFrame(() => { el?.focus(); el?.setSelectionRange(r.cursor, r.cursor); });
  };
  const onDrop = (e: DragEvent) => { e.preventDefault(); setDragging(false); if (e.dataTransfer.files.length) setFiles((f) => [...f, ...Array.from(e.dataTransfer.files)]); };
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); await loadMsgs(); setError(""); } catch (e) { setError((e as Error).message); } };
  const react = (mid: string, emoji: string) => { setReactFor(null); act(() => api(`/api/messages/${mid}/reactions`, { method: "POST", body: { emoji } })); };
  const toComputer = async (a: Attachment) => {
    try {
      const r = await saveToComputer(`/api/messages/attachments/${a.id}/content`, a.name);
      setNote(r === "saved" ? `Saved ${a.name} to your computer.` : r === "downloaded" ? `Downloading ${a.name}.` : "");
    } catch (e) { setError((e as Error).message); }
  };

  if (!conv) return <div className="msg-pane">{error ? <div className="error">{error}</div> : <Loading label="Opening conversation…" />}</div>;
  return (
    <div className={`msg-pane${dragging ? " dragging" : ""}`} onDragOver={(e) => { if (e.dataTransfer.types.includes("Files")) { e.preventDefault(); setDragging(true); } }} onDragLeave={(e) => { if (e.currentTarget === e.target) setDragging(false); }} onDrop={onDrop}>
      <header className="thread-head">
        <button className="mini ghost back" onClick={onGone} aria-label="Back to conversations">←</button>
        <span className={`avatar${conv.kind === "group" ? " group" : ""}`}>{conv.kind === "group" ? "#" : <Face id={conv.members.find((m) => m.id !== meId)?.id} name={conv.name} />}</span>
        <div className="thread-title"><b>{conv.name}</b><small>{conv.kind === "group" ? `${conv.members.length} people · ${conv.members.map((m) => m.displayName).join(", ")}` : "Direct message"}</small></div>
        <span className="spacer" />
        <button className={`btn ghost${panel === "files" ? " on" : ""}`} onClick={() => setPanel(panel === "files" ? null : "files")}>Files ({conv.files.length})</button>
        {conv.kind === "group" && <button className={`btn ghost${panel === "people" ? " on" : ""}`} onClick={() => setPanel(panel === "people" ? null : "people")}>People</button>}
      </header>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {note && <div className="banner closed" onClick={() => setNote("")}>{note}</div>}
      <div className="thread-body">
        <div className="thread-scroll" ref={scroller}>
          {more && <button className="mini ghost older" onClick={older}>Show earlier messages</button>}
          {msgs.length === 0 && <EmptyState icon="chat" title="No messages yet" hint="Say hello 👋 or drop a file here." />}
          {msgs.map((m, i) => {
            const prev = msgs[i - 1];
            const newDay = !prev || dayLabel(prev.createdAt) !== dayLabel(m.createdAt);
            if (m.kind === "system") return <div key={m.id}>{newDay && <div className="day-line"><span>{dayLabel(m.createdAt)}</span></div>}<div className="sys-msg">{m.body} · {timeShort(m.createdAt)}</div></div>;
            const tight = !newDay && groupsWith(prev, m);
            return (
              <div key={m.id}>
                {newDay && <div className="day-line"><span>{dayLabel(m.createdAt)}</span></div>}
                <div className={`msg${m.mine ? " mine" : ""}${tight ? " tight" : ""}`}>
                  {!tight && <div className="msg-meta"><b>{m.mine ? "You" : m.senderName}</b><time title={fmtDate(m.createdAt)}>{timeShort(m.createdAt)}</time></div>}
                  <div className="msg-bubble-row">
                    {m.deleted ? <div className="bubble deleted">Message deleted</div> : editing?.id === m.id ? (
                      <div className="bubble editing">
                        <textarea autoFocus value={editing.body} onChange={(e) => setEditing({ ...editing, body: e.target.value })} rows={2}
                          onKeyDown={(e) => { if (e.key === "Escape") setEditing(null); if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); act(async () => { await api(`/api/messages/${m.id}`, { method: "PUT", body: { body: editing.body } }); setEditing(null); }); } }} />
                        <small>Enter to save · Esc to cancel</small>
                      </div>
                    ) : (
                      <div className={`bubble${onlyEmoji(m.body) && m.attachments.length === 0 ? " big-emoji" : ""}`}>
                        {m.body && <div className="msg-text">{m.body}</div>}
                        {m.attachments.map((a) => (
                          <div key={a.id} className="att">
                            {isImage(a.name) && <a href={`/api/messages/attachments/${a.id}/content?inline=true`} target="_blank" rel="noreferrer"><img src={`/api/messages/attachments/${a.id}/content?inline=true`} alt={a.name} /></a>}
                            <div className="att-row">
                              <span className="att-icon">📎</span>
                              <span className="att-name"><b>{a.name}</b><small>{fmtSize(a.size)}{a.version > 1 && ` · version ${a.version}`}</small></span>
                              <button className="mini ghost" onClick={() => toComputer(a)}>Download</button>
                              {can("files.upload") && <button className="mini ghost" onClick={() => setSaving(a)}>Save to Files…</button>}
                            </div>
                          </div>
                        ))}
                        {m.editedAt && <small className="edited">edited</small>}
                      </div>
                    )}
                    {!m.deleted && editing?.id !== m.id && (
                      <div className="msg-tools">
                        <button title="React" onClick={() => setReactFor(reactFor === m.id ? null : m.id)}>☺</button>
                        {m.mine && <button title="Edit" onClick={() => setEditing({ id: m.id, body: m.body })}>✎</button>}
                        {(m.mine || conv.canModerate) && <button title="Delete" onClick={() => { if (confirm(m.mine ? "Delete this message? Its files go too unless another message uses them." : `Remove ${m.senderName}'s message? This is recorded in the audit trail.`)) act(() => api(`/api/messages/${m.id}`, { method: "DELETE" })); }}>🗑</button>}
                        {reactFor === m.id && <div className="react-pop">{QUICK_REACTIONS.concat(EMOJI.filter((e) => !QUICK_REACTIONS.includes(e)).slice(0, 18)).map((e) => <button key={e} onClick={() => react(m.id, e)}>{e}</button>)}</div>}
                      </div>
                    )}
                  </div>
                  {m.reactions.length > 0 && (
                    <div className="reactions">{m.reactions.map((r) => <button key={r.emoji} className={r.mine ? "on" : ""} title={r.names.join(", ")} onClick={() => react(m.id, r.emoji)}>{r.emoji} <b>{r.count}</b></button>)}</div>
                  )}
                  {m.mine && i === msgs.length - 1 && m.seen && <small className="seen">Seen</small>}
                </div>
              </div>
            );
          })}
        </div>
        {panel === "files" && <FilesPanel conv={conv} onSave={setSaving} onDownload={toComputer} onClose={() => setPanel(null)} />}
        {panel === "people" && <PeoplePanel conv={conv} onChanged={() => { loadConv(); loadMsgs(); onChanged(); }} onLeft={onGone} onClose={() => setPanel(null)} />}
      </div>
      <div className="composer">
        {files.length > 0 && <div className="pending">{files.map((f, i) => <span key={i} className="chip">📎 {f.name} <small>{fmtSize(f.size)}</small><button onClick={() => setFiles(files.filter((_, j) => j !== i))} aria-label={`Remove ${f.name}`}>×</button></span>)}</div>}
        {tray && <div className="emoji-tray" role="listbox" aria-label="Emoji">{EMOJI.map((e) => <button key={e} onClick={() => addEmoji(e)}>{e}</button>)}</div>}
        <div className="composer-row">
          <button className={`icon-btn${tray ? " on" : ""}`} onClick={() => setTray(!tray)} aria-label="Emoji">☺</button>
          <button className="icon-btn" onClick={() => fileInput.current?.click()} aria-label="Attach files">📎</button>
          <input ref={fileInput} type="file" multiple hidden onChange={(e) => { if (e.target.files) setFiles([...files, ...Array.from(e.target.files)]); e.target.value = ""; }} />
          <textarea ref={box} rows={1} placeholder={`Message ${conv.name}`} value={text} onChange={(e) => setText(e.target.value)} onKeyDown={onKey} maxLength={4000} />
          <button className="btn primary" disabled={sending || (!text.trim() && files.length === 0)} onClick={send}>{sending ? "Sending…" : "Send"}</button>
        </div>
        <small className="hint">Enter sends · Shift+Enter for a new line · drop files anywhere here. Files keep their exact names; the same name again becomes its next version.</small>
      </div>
      {dragging && <div className="drop-cover">Drop to attach. Names stay exactly as they are.</div>}
      {saving && <SaveToFiles att={saving} onClose={() => setSaving(null)} onDone={(m) => { setSaving(null); setNote(m); }} />}
    </div>
  );
}

function FilesPanel({ conv, onSave, onDownload, onClose }: { conv: ConvDetail; onSave: (a: Attachment) => void; onDownload: (a: Attachment) => void; onClose: () => void }) {
  const { can } = useAuth();
  return (
    <aside className="side-panel">
      <div className="side-head"><b>Files in this conversation</b><button className="mini ghost" onClick={onClose}>Close</button></div>
      {conv.files.length === 0 && <p className="muted">No files yet.</p>}
      {conv.files.map((f) => {
        const a = { id: f.id, fileId: f.fileId, name: f.name, version: f.version, size: f.size };
        return (
          <div key={f.id} className="side-file">
            <b>{f.name}</b><small>{f.version > 1 ? `Version ${f.version} · ` : ""}{fmtSize(f.size)} · {f.senderName} · {fmtDate(f.createdAt)}</small>
            <div><button className="mini ghost" onClick={() => onDownload(a)}>Download</button>{can("files.upload") && <button className="mini ghost" onClick={() => onSave(a)}>Save to Files…</button>}</div>
          </div>
        );
      })}
      <p className="hint">These are stored with the conversation and only its members can open them. Save to Files puts a copy in a File Explorer folder.</p>
    </aside>
  );
}

function PeoplePanel({ conv, onChanged, onLeft, onClose }: { conv: ConvDetail; onChanged: () => void; onLeft: () => void; onClose: () => void }) {
  const { state } = useAuth();
  const meId = state.status === "signedIn" ? state.me.id : "";
  const [people, setPeople] = useState<Person[]>([]);
  const [adding, setAdding] = useState(false);
  const [name, setName] = useState(conv.name);
  const [error, setError] = useState("");
  useEffect(() => { if (conv.canManage) api<Person[]>("/api/messages/people").then(setPeople).catch(() => undefined); }, [conv.canManage]);
  const act = async (fn: () => Promise<unknown>, after = onChanged) => { try { await fn(); setError(""); after(); } catch (e) { setError((e as Error).message); } };
  const outside = people.filter((p) => !conv.members.some((m) => m.id === p.id));
  return (
    <aside className="side-panel">
      <div className="side-head"><b>People</b><button className="mini ghost" onClick={onClose}>Close</button></div>
      {error && <div className="error">{error}</div>}
      {conv.canManage && (
        <div className="rename"><input value={name} onChange={(e) => setName(e.target.value)} aria-label="Group name" /><button className="mini" disabled={!name.trim() || name === conv.name} onClick={() => act(() => api(`/api/messages/conversations/${conv.id}`, { method: "PUT", body: { name } }))}>Rename</button></div>
      )}
      {conv.members.map((m) => (
        <div key={m.id} className="side-person">
          <span className="avatar sm"><Face id={m.id} name={m.displayName} /></span><span>{m.displayName}{m.isOwner && <small> · owner</small>}{!m.isActive && <small> · inactive</small>}</span>
          {m.id === meId ? <button className="mini ghost danger-text" onClick={() => { if (confirm(`Leave ${conv.name}? You'll stop seeing it and its files.`)) act(() => api(`/api/messages/conversations/${conv.id}/members/${m.id}`, { method: "DELETE" }), onLeft); }}>Leave</button>
            : conv.canManage && <button className="mini ghost" onClick={() => act(() => api(`/api/messages/conversations/${conv.id}/members/${m.id}`, { method: "DELETE" }))}>Remove</button>}
        </div>
      ))}
      {conv.canManage && (adding ? (
        <div className="pick-list">{outside.length === 0 && <span className="muted">Everyone who can use messages is already here.</span>}
          {outside.map((p) => <button key={p.id} className="pick-row person" onClick={() => act(async () => { await api(`/api/messages/conversations/${conv.id}/members`, { method: "POST", body: { userIds: [p.id] } }); })}><span className="avatar sm"><Face id={p.id} name={p.displayName} /></span><span>{p.displayName}</span><small>Add</small></button>)}</div>
      ) : <button className="mini" onClick={() => setAdding(true)}>+ Add people</button>)}
    </aside>
  );
}

function SaveToFiles({ att, onClose, onDone }: { att: Attachment; onClose: () => void; onDone: (m: string) => void }) {
  const [clash, setClash] = useState<{ folderId: string | null; path: string } | null>(null);
  const [error, setError] = useState("");
  const save = async (folderId: string | null, path: string, asNewVersion = false) => {
    try {
      const r = await api<{ version: number; outcome: string }>(`/api/messages/attachments/${att.id}/save-to-files`, { method: "POST", body: { folderId, asNewVersion } });
      onDone(`Saved to ${path} as ${att.name}${r.outcome === "versioned" ? ` (version ${r.version})` : ""}.`);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && /already in that folder/.test(e.message)) setClash({ folderId, path });
      else setError((e as Error).message);
    }
  };
  if (clash) return (
    <Modal title={`${att.name} is already in that folder`} onClose={onClose}
      actions={<><button className="rb" onClick={() => setClash(null)}>Pick another folder</button><button className="rb primary" onClick={() => save(clash.folderId, clash.path, true)}>Save as a new version of it</button></>}>
      <p>{clash.path} already has a file named {att.name}. Names are never changed, so save it as that file's next version or pick another folder.</p>
    </Modal>
  );
  return <FolderPicker title={`Save ${att.name} to Files`} button="Save here" onClose={onClose} note={error || `It keeps the exact name ${att.name}.`} onPick={(id, path) => save(id, path)} />;
}

import type { Timers } from "./signal";

/** A fake clock for tests: time only moves when advance() is called, and due timers run then, in order. */
export class FakeTimers implements Timers {
  private time = 0;
  private nextId = 0;
  private pending: { id: number; at: number; callback: () => void }[] = [];

  now = () => this.time;

  setTimeout(callback: () => void, ms: number): () => void {
    const id = this.nextId++;
    this.pending.push({ id, at: this.time + Math.max(0, ms), callback });
    return () => {
      this.pending = this.pending.filter((t) => t.id !== id);
    };
  }

  advance(ms: number): void {
    const end = this.time + ms;
    for (;;) {
      const due = this.pending.filter((t) => t.at <= end).sort((a, b) => a.at - b.at || a.id - b.id)[0];
      if (!due) break;
      this.pending = this.pending.filter((t) => t.id !== due.id);
      this.time = due.at;
      due.callback();
    }
    this.time = end;
  }

  get pendingCount(): number {
    return this.pending.length;
  }
}

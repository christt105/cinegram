<template>
  <section id="health" class="glass-panel settings-card health-card" aria-labelledby="health-title">
    <div class="health-header">
      <h2 id="health-title">Health</h2>
      <span v-if="report" class="badge" :class="`tone-${verdictTone[report.status]}`">{{ verdictLabel[report.status] }}</span>
    </div>

    <p v-if="error" class="message tone-bad">{{ error }}</p>

    <template v-if="report">
      <ul v-if="report.problems.length || report.warnings.length" class="messages">
        <li v-for="problem in report.problems" :key="problem" class="message tone-bad">{{ problem }}</li>
        <li v-for="warning in report.warnings" :key="warning" class="message tone-warn">{{ warning }}</li>
      </ul>

      <div class="status-row">
        <div class="status-main">
          <span class="label">Telegram bot</span>
          <span class="value" :class="`tone-${botTone}`">{{ botLabel }}</span>
        </div>
        <p class="status-detail">{{ botDetail }}</p>
      </div>
      <div v-if="report.account" class="status-row">
        <div class="status-main">
          <span class="label">Account session</span>
          <span class="value" :class="`tone-${accountStateTone}`">{{ accountLabel }}</span>
        </div>
        <p v-if="report.account.problem" class="status-detail">{{ report.account.problem }}</p>
      </div>
      <div class="status-row">
        <div class="status-main">
          <span class="label">Jellyfin</span>
          <span class="value" :class="`tone-${jellyfinTone}`">{{ jellyfinLabel }}</span>
        </div>
        <p v-if="jellyfin?.error" class="status-detail">{{ jellyfin.error }}</p>
      </div>
      <div v-for="loop in report.loops" :key="loop.name" class="status-row">
        <div class="status-main">
          <span class="label">{{ loopLabel[loop.name] ?? loop.name }}</span>
          <span class="value" :class="`tone-${loopTone[loop.state]}`">{{ loopStateLabel[loop.state] }}</span>
        </div>
        <p class="status-detail">{{ loopDetail(loop) }}</p>
      </div>
    </template>
    <p v-else-if="!error" class="label">Loading…</p>
  </section>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';
import type { AccountSession, BotState, HealthVerdict, LoopState } from '../../api/cinegram';
import { loopLabel, useSystemStatus } from '../../composables/useSystemStatus';
import { formatSince } from '../../utils/format';

/** The bot, the account, Jellyfin and every loop, from the app-wide status poll. Problems are written under their row. */
type Tone = 'good' | 'warn' | 'bad' | 'muted';

const verdictLabel: Record<HealthVerdict, string> = {
  ok: 'Healthy',
  starting: 'Starting',
  disabled: 'Bot disabled',
  unhealthy: 'Unhealthy',
};
const verdictTone: Record<HealthVerdict, Tone> = { ok: 'good', starting: 'warn', disabled: 'warn', unhealthy: 'bad' };

const botStateLabel: Record<BotState, string> = {
  starting: 'Starting',
  ready: 'Connected',
  failed: 'Failed to start',
  disabled: 'Disabled',
};

const accountStateLabel: Record<AccountSession, string> = {
  not_checked: 'Not checked yet',
  restored: 'Restored',
  missing: 'No saved session',
  failed: 'Could not resume',
};
const accountTone: Record<AccountSession, Tone> = { not_checked: 'muted', restored: 'good', missing: 'warn', failed: 'warn' };

const loopStateLabel: Record<LoopState, string> = {
  waiting: 'Waiting',
  running: 'Running',
  done: 'Done',
  skipped: 'Not started',
  stopped: 'Stopped',
  crashed: 'Crashed',
};
const loopTone: Record<LoopState, Tone> = {
  waiting: 'warn',
  running: 'good',
  done: 'good',
  skipped: 'muted',
  stopped: 'bad',
  crashed: 'bad',
};

const { health: report, healthError: error, status } = useSystemStatus();
const jellyfin = computed(() => status.value?.jellyfin ?? null);
const now = ref(Date.now());

const botLabel = computed(() => {
  const bot = report.value!.bot;
  if (bot.state === 'ready' && bot.answering === false) return 'Not answering';
  return botStateLabel[bot.state];
});

const botTone = computed<Tone>(() => {
  const bot = report.value!.bot;
  if (bot.state === 'ready') return bot.answering === false ? 'bad' : 'good';
  return { starting: 'warn', failed: 'bad', disabled: 'muted' }[bot.state] as Tone;
});

const botDetail = computed(() => {
  const bot = report.value!.bot;
  const since = `${botStateLabel[bot.state]} ${formatSince(bot.since, now.value)}`;
  return bot.last_answer ? `${since}. Telegram last answered at ${new Date(bot.last_answer).toLocaleString()}.` : `${since}.`;
});

const sentence = (text: string) => (/[.!?]$/.test(text.trim()) ? text.trim() : `${text.trim()}.`);

const loopDetail = (loop: { state: LoopState; problem: string | null; since: string }) => {
  const since = `${loopStateLabel[loop.state]} ${formatSince(loop.since, now.value)}.`;
  return loop.problem ? `${sentence(loop.problem)} ${since}` : since;
};

const jellyfinLabel = computed(() => {
  const j = jellyfin.value;
  if (!j) return 'Checking…';
  if (!j.configured) return 'Not configured';
  if (!j.reachable) return 'Unreachable';
  return j.authenticated ? 'Authenticated' : 'Token rejected';
});

const jellyfinTone = computed<Tone>(() => {
  const j = jellyfin.value;
  if (!j) return 'muted';
  if (!j.configured || !j.reachable) return 'warn';
  return j.authenticated ? 'good' : 'bad';
});

const accountLabel = computed(() => {
  const account = report.value!.account!;
  if (account.session === 'restored' && account.answering === false) return 'Not answering';
  const label = accountStateLabel[account.session];
  return account.session === 'restored' && account.premium ? `${label} (Premium)` : label;
});

const accountStateTone = computed<Tone>(() => {
  const account = report.value!.account!;
  return account.session === 'restored' && account.answering === false ? 'bad' : accountTone[account.session];
});

let clock: ReturnType<typeof setInterval> | null = null;

onMounted(() => {
  clock = setInterval(() => { now.value = Date.now(); }, 30000);
});

onUnmounted(() => {
  if (clock) clearInterval(clock);
});
</script>

<style scoped>
.health-card {
  padding: 1.5rem;
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.health-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
}

.health-header h2 {
  margin: 0;
}

.badge {
  padding: 0.2rem 0.7rem;
  border-radius: 999px;
  font-size: 0.85rem;
  font-weight: 600;
  background: rgba(255, 255, 255, 0.06);
}

.status-row {
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  padding-bottom: 0.5rem;
}

.status-main {
  display: flex;
  justify-content: space-between;
  gap: 1rem;
}

.status-detail {
  margin: 0;
  font-size: 0.82rem;
  color: var(--text-secondary);
  overflow-wrap: anywhere;
}

.label {
  color: var(--text-secondary);
}

.value {
  font-weight: 600;
  text-align: right;
}

.messages {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.4rem;
}

.message {
  margin: 0;
  font-size: 0.9rem;
  overflow-wrap: anywhere;
}

.tone-good { color: #4ade80; }
.tone-warn { color: #fbbf24; }
.tone-bad { color: #f87171; }
.tone-muted { color: var(--text-secondary); }
</style>

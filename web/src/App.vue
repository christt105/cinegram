<template>
  <div class="dashboard">
    <aside class="sidebar">
      <div class="logo">
        <img src="/logo-mark.png" alt="" class="logo-mark" />
        <div class="logo-text">
          <span class="logo-name">Cinegram</span>
          <span class="logo-subtitle label-caps">Media Management</span>
        </div>
      </div>

      <nav class="nav-menu">
        <router-link to="/movies" class="nav-item" active-class="active">
          <span class="nav-icon"><Film :size="20" aria-hidden="true" /></span>
          <span class="nav-text">Movies</span>
        </router-link>
        <router-link to="/series" class="nav-item" active-class="active">
          <span class="nav-icon"><Tv :size="20" aria-hidden="true" /></span>
          <span class="nav-text">Series</span>
        </router-link>
        <router-link to="/telegram" class="nav-item" active-class="active">
          <span class="nav-icon"><Send :size="20" aria-hidden="true" /></span>
          <span class="nav-text">Telegram<span class="nav-text-long"> Library</span></span>
        </router-link>
        <router-link to="/queue" class="nav-item" active-class="active">
          <span class="nav-icon">
            <List :size="20" aria-hidden="true" />
            <span v-if="failedTransfers" class="nav-marker tone-bad" aria-hidden="true"></span>
          </span>
          <span class="nav-text">Transfers<span v-if="transfersExtra" class="sr-only">{{ transfersExtra }}</span></span>
          <span v-if="activeTransfers" class="nav-count" aria-hidden="true">{{ activeTransfers }}</span>
        </router-link>
        <router-link to="/downloads" class="nav-item" active-class="active">
          <span class="nav-icon">
            <FolderDown :size="20" aria-hidden="true" />
          </span>
          <span class="nav-text">Downloads<span v-if="pendingDownloads" class="sr-only">, {{ pendingDownloads }} pending</span></span>
          <span v-if="pendingDownloads" class="nav-count" aria-hidden="true">{{ pendingDownloads }}</span>
        </router-link>
        <router-link to="/system" class="nav-item nav-system" active-class="active">
          <span class="nav-icon">
            <Activity :size="20" aria-hidden="true" />
            <span v-if="verdict" class="nav-marker nav-verdict" :class="`tone-${verdict.tone}`" aria-hidden="true"></span>
          </span>
          <span class="nav-text">System<span v-if="systemExtra" class="sr-only">{{ systemExtra }}</span></span>
          <span v-if="anomalies" class="nav-count" aria-hidden="true">{{ anomalies }}</span>
        </router-link>
      </nav>

      <router-link :to="{ path: '/system', hash: '#health' }" class="server-status" :class="`tone-${verdict?.tone ?? 'muted'}`">
        <span class="status-indicator" aria-hidden="true"></span>
        <span><span class="sr-only">System status: </span>{{ verdict?.text ?? 'Checking status…' }}</span>
      </router-link>

      <a
        class="sidebar-footer"
        href="https://github.com/christt105/cinegram"
        target="_blank"
        rel="noopener noreferrer"
      >
        <Github :size="16" />
        <span>View on GitHub</span>
      </a>
    </aside>

    <main class="main-content" ref="mainContent">
      <header class="header" :class="{ 'header-phone-only': !isMediaRoute }">
        <div v-if="isMediaRoute" class="search-bar" role="search">
          <Search :size="18" class="search-icon" aria-hidden="true" />
          <input type="text" v-model="searchQuery" placeholder="Search for movies, series..." aria-label="Search titles" />
        </div>
        <router-link to="/system" class="system-shortcut" active-class="active" :aria-label="`System${systemExtra}`">
          <Activity :size="22" aria-hidden="true" />
          <span v-if="verdict" class="nav-marker" :class="`tone-${verdict.tone}`" aria-hidden="true"></span>
          <span v-if="anomalies" class="nav-count" aria-hidden="true">{{ anomalies }}</span>
        </router-link>
      </header>

      <router-view
        :searchQuery="searchQuery"
        :jellyfinItems="jellyfinItems"
        :telegramMovies="telegramMovies"
        :telegramSeries="telegramSeries"
        :loading="loading"
        :jellyfinError="jellyfinError"
        :catalogError="catalogError"
        @refresh="fetchItems"
      />
    </main>

    <ScrollToTop :target="mainContent" />
    <ToastRegion />
    <ConfirmDialog
      v-if="confirmApi.pending.value"
      :key="confirmApi.pending.value.id"
      v-bind="confirmApi.pending.value"
      @settle="confirmApi.settle"
    />
  </div>
</template>

<script setup lang="ts">
import { Film, Tv, Send, Activity, Search, List, Github, FolderDown } from 'lucide-vue-next';
import { onMounted, ref, computed, nextTick } from 'vue';
import { useRouter, useRoute } from 'vue-router';
import { useJellyfin } from './api/jellyfin';
import { useCatalog } from './api/cinegram';
import ScrollToTop from './components/ScrollToTop.vue';
import ToastRegion from './components/ToastRegion.vue';
import ConfirmDialog from './components/ConfirmDialog.vue';
import { provideSystemStatus } from './composables/useSystemStatus';
import { provideNotifications } from './composables/useNotifications';
import { provideConfirm } from './composables/useConfirm';

const { status, verdict } = provideSystemStatus();
provideNotifications();
const confirmApi = provideConfirm();

const pendingDownloads = computed(() => status.value?.watched_pending ?? 0);
const activeTransfers = computed(() => {
  const s = status.value;
  return s ? s.downloads.running + s.downloads.queued + s.uploads.running + s.uploads.queued : 0;
});
const failedTransfers = computed(() => {
  const s = status.value;
  return s ? s.downloads.failed + s.uploads.failed : 0;
});
const anomalies = computed(() => status.value?.orphans ?? 0);

const extra = (parts: string[]) => parts.map(part => `, ${part}`).join('');
const transfersExtra = computed(() => extra([
  ...(activeTransfers.value ? [`${activeTransfers.value} active`] : []),
  ...(failedTransfers.value ? [`${failedTransfers.value} failed`] : []),
]));
const systemExtra = computed(() => extra([
  ...(verdict.value ? [verdict.value.text] : []),
  ...(anomalies.value ? [`${anomalies.value} ${anomalies.value === 1 ? 'anomaly' : 'anomalies'}`] : []),
]));

const searchQuery = ref('');

// Restore scroll position of the main content area on back/forward navigation.
// The scrollable element is <main>, not the window, so vue-router's built-in
// scrollBehavior can't handle it.
const mainContent = ref<HTMLElement | null>(null);
const router = useRouter();
const route = useRoute();
const scrollPositions = new Map<string, number>();

const isMediaRoute = computed(() => ['movies', 'series', 'telegram'].includes(route.name as string));

router.beforeEach((_to, from) => {
  if (mainContent.value) {
    scrollPositions.set(from.fullPath, mainContent.value.scrollTop);
  }
  return true;
});

router.afterEach((to) => {
  const saved = scrollPositions.get(to.fullPath) ?? 0;
  nextTick(() => {
    requestAnimationFrame(() => {
      if (mainContent.value) mainContent.value.scrollTop = saved;
    });
  });
});

const { items: jellyfinItems, loading: jellyfinLoading, error: jellyfinError, fetchItems: fetchJellyfin } = useJellyfin();
const { telegramMovies, telegramSeries, loading: catalogLoading, error: catalogError, fetchTelegramMovies, fetchTelegramSeries } = useCatalog();

const loading = computed(() => jellyfinLoading.value || catalogLoading.value);

const fetchItems = () => {
  fetchJellyfin();
  fetchTelegramMovies();
  fetchTelegramSeries();
};

onMounted(() => {
  fetchItems();
});
</script>

<style>
.dashboard {
  display: flex;
  width: 100%;
  height: 100vh;
}

/* Sidebar */
.sidebar {
  width: 264px;
  flex-shrink: 0;
  display: flex;
  flex-direction: column;
  padding: var(--sp-lg) var(--sp-md);
  background: rgba(32, 31, 31, 0.5);
  backdrop-filter: blur(var(--glass-blur));
  -webkit-backdrop-filter: blur(var(--glass-blur));
  border-right: 1px solid var(--glass-border);
}

.logo {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: var(--sp-lg);
  padding: 0 8px;
}

.logo-mark {
  width: 44px;
  height: 44px;
  object-fit: contain;
  filter: drop-shadow(0 4px 12px rgba(157, 80, 187, 0.4));
}

.logo-text {
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.logo-name {
  font-weight: 800;
  font-size: 1.5rem;
  letter-spacing: -0.02em;
  color: var(--primary);
  line-height: 1;
}

.logo-subtitle {
  color: var(--on-surface-variant);
  opacity: 0.7;
}

.nav-menu {
  display: flex;
  flex-direction: column;
  gap: 8px;
  flex-grow: 1;
}

.nav-item {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 12px 16px;
  border-radius: var(--r-lg);
  color: var(--on-surface-variant);
  text-decoration: none;
  font-weight: 600;
  transition: all 0.2s ease;
}

.nav-item:hover {
  background: var(--surface-container-high);
  color: var(--on-surface);
}

.nav-item:active {
  transform: scale(0.97);
}

.nav-item.active {
  background: rgba(42, 42, 42, 0.5);
  color: var(--primary);
  border-right: 2px solid var(--primary);
  font-weight: 700;
}

.nav-icon {
  position: relative;
  display: inline-flex;
}

.nav-count {
  margin-left: auto;
  min-width: 20px;
  height: 20px;
  padding: 0 6px;
  border-radius: var(--r-full);
  background: var(--primary-container);
  color: var(--on-primary-container);
  font-size: 0.72rem;
  font-weight: 700;
  line-height: 20px;
  text-align: center;
}

.nav-marker {
  position: absolute;
  top: -3px;
  right: -4px;
  width: 9px;
  height: 9px;
  border-radius: 50%;
  border: 1.5px solid var(--surface);
}

.nav-marker.tone-good { background: var(--success); }
.nav-marker.tone-warn { background: var(--warning); }
.nav-marker.tone-bad { background: var(--error); }

.nav-verdict {
  display: none;
}

.server-status {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 14px 16px;
  background: var(--surface-container-lowest);
  border-radius: var(--r-lg);
  border: 1px solid var(--glass-border);
  font-size: 0.8rem;
  color: var(--on-surface-variant);
  text-decoration: none;
  transition: border-color 0.2s ease;
}

.server-status:hover {
  border-color: var(--glass-border-hover);
  color: var(--on-surface);
}

.status-indicator {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  flex-shrink: 0;
  background: var(--outline);
}

.server-status.tone-good .status-indicator { background: var(--success); box-shadow: 0 0 10px var(--success); }
.server-status.tone-warn .status-indicator { background: var(--warning); box-shadow: 0 0 10px var(--warning); }
.server-status.tone-bad .status-indicator { background: var(--error); box-shadow: 0 0 10px var(--error); }

.sidebar-footer {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  margin-top: 10px;
  padding: 10px 16px;
  border-radius: var(--r-lg);
  color: var(--on-surface-variant);
  text-decoration: none;
  font-size: 0.8rem;
  font-weight: 600;
  transition: all 0.2s ease;
}

.sidebar-footer:hover {
  color: var(--on-surface);
  background: var(--surface-container-high);
}

/* Main Content */
.main-content {
  position: relative;
  flex-grow: 1;
  padding: var(--sp-md) var(--sp-lg);
  display: flex;
  flex-direction: column;
  overflow-y: auto;
  overflow-x: hidden;
  min-width: 0;
}

.header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: var(--sp-lg);
  gap: var(--sp-md);
}

.header-phone-only,
.system-shortcut {
  display: none;
}

.search-bar {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 20px;
  flex-grow: 1;
  max-width: 560px;
  border-radius: var(--r-full);
  background: var(--surface-container-lowest);
  border: 1px solid var(--outline-variant);
  transition: all 0.2s ease;
}

.search-bar:focus-within {
  border-color: var(--primary);
  box-shadow: 0 0 0 3px rgba(237, 177, 255, 0.15);
}

.search-icon {
  color: var(--on-surface-variant);
}

.search-bar input {
  background: transparent;
  border: none;
  color: var(--on-surface);
  font-family: inherit;
  font-size: 0.95rem;
  width: 100%;
  min-height: 24px;
  outline: none;
}

.search-bar input::placeholder {
  color: var(--on-surface-variant);
}

.content-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-end;
  gap: var(--sp-md);
  margin-bottom: var(--sp-md);
}

.content-header h1 {
  font-size: 2rem;
  font-weight: 700;
  letter-spacing: -0.01em;
}

.content-subtitle {
  color: var(--on-surface-variant);
  font-size: 0.9rem;
  margin-top: 4px;
}

.filters {
  display: flex;
  gap: 12px;
  align-items: center;
}

.media-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(210px, 1fr));
  gap: var(--sp-md);
  padding-bottom: var(--sp-lg);
}

.state-message {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  height: 240px;
  gap: 16px;
  color: var(--on-surface-variant);
}

.state-message.error {
  color: var(--error);
}

.local-warning {
  background: rgba(147, 0, 10, 0.15);
  border: 1px solid rgba(255, 180, 171, 0.3);
  padding: 12px 16px;
  border-radius: var(--r-lg);
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: var(--sp-md);
  color: var(--error);
  font-size: 0.9rem;
}

/* Settings styling */
.settings-container {
  padding: 8px;
  display: flex;
  flex-direction: column;
  gap: var(--sp-md);
}

.settings-container h1 {
  font-size: 2rem;
  font-weight: 700;
  letter-spacing: -0.01em;
}

.settings-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(320px, 1fr));
  gap: var(--sp-md);
}

.settings-card {
  padding: var(--sp-md);
  border-radius: var(--r-xl);
}

.settings-card h2 {
  margin-bottom: 20px;
  font-size: 1.15rem;
  font-weight: 700;
  border-bottom: 1px solid var(--glass-border);
  padding-bottom: 12px;
}

.status-item {
  display: flex;
  justify-content: space-between;
  padding: 10px 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
}

.status-item:last-child {
  border-bottom: none;
}

.status-item .label {
  color: var(--on-surface-variant);
  font-weight: 500;
}

.status-item .value {
  color: var(--on-surface);
  font-weight: 600;
}

.success-text {
  color: var(--success);
}

.error-text {
  color: var(--error);
}

.warning-text {
  color: var(--warning);
}

/* Mobile Responsive Layout */
@media (max-width: 768px) {
  .dashboard {
    flex-direction: column;
  }

  .sidebar {
    position: fixed;
    bottom: 0;
    left: 0;
    width: 100%;
    height: calc(var(--phone-nav-height) + env(safe-area-inset-bottom));
    padding: 0 8px env(safe-area-inset-bottom);
    flex-direction: row;
    justify-content: space-around;
    align-items: center;
    border-radius: var(--r-2xl) var(--r-2xl) 0 0;
    border-right: none;
    border-top: 1px solid var(--glass-border);
    z-index: 100;
    background: var(--glass-bg-strong);
    box-shadow: 0 -4px 20px rgba(0, 0, 0, 0.5);
  }

  .logo, .server-status, .sidebar-footer {
    display: none;
  }

  .nav-menu {
    flex-direction: row;
    justify-content: space-around;
    align-items: center;
    width: 100%;
  }

  .nav-item {
    flex-direction: column;
    gap: 4px;
    padding: 8px 2px;
    flex: 1 1 0;
    min-width: 44px;
    text-align: center;
  }

  .nav-item .nav-text {
    font-size: 0.75rem;
    display: block;
    white-space: nowrap;
  }

  .nav-text-long,
  .nav-system {
    display: none;
  }

  .nav-count {
    position: absolute;
    top: -6px;
    left: calc(50% + 4px);
    margin-left: 0;
  }

  .nav-item {
    position: relative;
  }

  .nav-marker {
    right: auto;
    left: -5px;
  }

  .nav-verdict {
    display: block;
  }

  .nav-item.active {
    background: transparent;
    border-right: none;
    color: var(--primary);
  }

  .main-content {
    padding: var(--sp-sm);
    padding-bottom: calc(var(--phone-nav-height) + env(safe-area-inset-bottom) + 18px);
  }

  .header {
    flex-direction: row;
    margin-bottom: var(--sp-sm);
    gap: 12px;
  }

  .header-phone-only {
    display: flex;
    justify-content: flex-end;
  }

  .system-shortcut {
    position: relative;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;
    width: 44px;
    height: 44px;
    border-radius: var(--r-full);
    border: 1px solid var(--outline-variant);
    background: var(--surface-container-lowest);
    color: var(--on-surface-variant);
  }

  .system-shortcut.active {
    color: var(--primary);
    border-color: var(--primary);
  }

  .system-shortcut .nav-marker {
    top: 4px;
    left: 4px;
    right: auto;
  }

  .system-shortcut .nav-count {
    top: -4px;
    left: auto;
    right: -6px;
  }

  .search-bar {
    max-width: 100%;
  }

  .content-header {
    flex-direction: column;
    align-items: flex-start;
    gap: 16px;
  }

  .media-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 12px;
  }
}
</style>

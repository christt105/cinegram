<template>
  <div class="maintenance-block">
    <h3>Database backup</h3>
    <p class="maintenance-text">A copy of the database file as it is now, with every title, collection, file reference and task.</p>
    <a class="glass-button backup-link" :href="databaseBackupUrl" download>
      <Download :size="16" aria-hidden="true" /> Download database backup
    </a>
  </div>
</template>

<script setup lang="ts">
import { Download } from 'lucide-vue-next'
import { databaseBackupUrl } from '../../api/cinegram'
</script>

<style scoped src="./maintenance.css"></style>
<style scoped>
.backup-link {
  align-self: flex-start;
  text-decoration: none;
}

@media (max-width: 768px) {
  .backup-link {
    min-height: 44px;
  }
}
</style>

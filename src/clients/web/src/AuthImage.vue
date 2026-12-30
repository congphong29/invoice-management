<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { fetchImageObjectUrl } from './api'

const props = defineProps<{ src: string; alt?: string }>()
const objectUrl = ref<string | null>(null)
const failed = ref(false)

async function load() {
  objectUrl.value = null
  failed.value = false
  try {
    objectUrl.value = await fetchImageObjectUrl(props.src)
  } catch {
    failed.value = true
  }
}

onMounted(load)
watch(() => props.src, load)
</script>

<template>
  <a v-if="objectUrl" :href="objectUrl" target="_blank" rel="noopener">
    <img :src="objectUrl" :alt="alt ?? ''" class="thumb" />
  </a>
  <span v-else-if="failed" class="muted" title="Không tải được ảnh">🖼️</span>
  <span v-else class="muted">…</span>
</template>

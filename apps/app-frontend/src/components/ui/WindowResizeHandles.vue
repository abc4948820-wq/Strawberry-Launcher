<!-- SPDX-FileCopyrightText: 2026 Axolotl Team -->
<!-- SPDX-License-Identifier: GPL-3.0-only -->

<template>
    <div v-if="enabled" class="window-resize-handles" aria-hidden="true">
        <div
            v-for="handle in handles"
            :key="handle.direction"
            class="window-resize-handle"
            :class="`window-resize-${handle.direction}`"
            @mousedown.prevent="startResize(handle.direction)"
        />
    </div>
</template>

<script setup lang="ts">
import { getCurrentWindow, type ResizeDirection } from '@tauri-apps/api/window'

const props = withDefaults(defineProps<{ enabled?: boolean }>(), {
    enabled: true,
})

const handles: ReadonlyArray<{ direction: ResizeDirection }> = [
    { direction: 'North' },
    { direction: 'South' },
    { direction: 'East' },
    { direction: 'West' },
    { direction: 'NorthEast' },
    { direction: 'NorthWest' },
    { direction: 'SouthEast' },
    { direction: 'SouthWest' },
]

async function startResize(direction: ResizeDirection) {
    if (!props.enabled) {
        return
    }
    try {
        await getCurrentWindow().startResizeDragging(direction)
    } catch (error) {
        console.warn('Failed to start window resizing', error)
    }
}
</script>

<style scoped>
.window-resize-handles {
    position: fixed;
    z-index: 2147483000;
    inset: 0;
    pointer-events: none;
}

.window-resize-handle {
    position: absolute;
    pointer-events: auto;
    user-select: none;
}

.window-resize-North {
    top: 0;
    right: 12px;
    left: 12px;
    height: 6px;
    cursor: ns-resize;
}

.window-resize-South {
    right: 12px;
    bottom: 0;
    left: 12px;
    height: 6px;
    cursor: ns-resize;
}

.window-resize-East {
    top: 12px;
    right: 0;
    bottom: 12px;
    width: 6px;
    cursor: ew-resize;
}

.window-resize-West {
    top: 12px;
    bottom: 12px;
    left: 0;
    width: 6px;
    cursor: ew-resize;
}

.window-resize-NorthEast {
    top: 0;
    right: 0;
    width: 12px;
    height: 12px;
    cursor: nesw-resize;
}

.window-resize-NorthWest {
    top: 0;
    left: 0;
    width: 12px;
    height: 12px;
    cursor: nwse-resize;
}

.window-resize-SouthEast {
    right: 0;
    bottom: 0;
    width: 12px;
    height: 12px;
    cursor: nwse-resize;
}

.window-resize-SouthWest {
    bottom: 0;
    left: 0;
    width: 12px;
    height: 12px;
    cursor: nesw-resize;
}
</style>

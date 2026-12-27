<!-- SPDX-FileCopyrightText: 2026 Axolotl Team -->
<!-- SPDX-License-Identifier: GPL-3.0-only -->

<template>
    <div
        aria-label="Strawberry"
        class="flex h-full items-center gap-2 font-extrabold text-[var(--color-text-primary)]"
    >
        <img aria-hidden="true" class="aspect-square h-full object-contain" :src="strawberryVisual" />
        <span v-if="!iconOnly" class="hidden text-sm tracking-wide xl:inline">Strawberry</span>
    </div>
</template>

<script setup lang="ts">
import strawberryVisual from '@modrinth/assets/branding/strawberry.svg?url'

defineProps<{
    iconOnly?: boolean
}>()
</script>

<!-- SPDX-FileCopyrightText: 2026 Axolotl Team -->
<!-- SPDX-License-Identifier: GPL-3.0-only -->

<script setup lang="ts">
import { ExternalIcon, GlobeIcon, IssuesIcon, ScaleIcon } from '@modrinth/assets'
import { Button, defineMessages, useVIntl } from '@modrinth/ui'
import { getVersion } from '@tauri-apps/api/app'
import { inject, onMounted, ref } from 'vue'

import strawberryLogo from '@/assets/strawberry.png'
import { AxolotlBrandConfig } from '@/config'

import SettingsSection from './SettingsSection.vue'

const { formatMessage } = useVIntl()
const version = ref('')
const replayOobe = inject<() => void>('replayOobe')

onMounted(() => {
    void getVersion()
        .then((resolved) => {
            version.value = resolved
        })
        .catch(() => {
            // keep empty version string; do not fail the settings category
        })
})

const messages = defineMessages({
    productTitle: {
        id: 'app.settings.about.product-title',
        defaultMessage: 'About {productName}',
    },
    productDescription: {
        id: 'app.settings.about.description',
        defaultMessage: 'Your last launcher.',
    },
    version: {
        id: 'app.settings.about.version',
        defaultMessage: 'Version {version}',
    },
    replayOobe: {
        id: 'app.settings.about.replay-oobe',
        defaultMessage: 'Run first-time setup again',
    },
    communitySupport: {
        id: 'app.settings.about.community-support',
        defaultMessage: 'Project & community',
    },
    projectWebsite: {
        id: 'app.settings.about.project-website',
        defaultMessage: 'Project website',
    },
    reportIssue: {
        id: 'app.settings.about.report-issue',
        defaultMessage: 'Issues & feedback',
    },
    licenseAttribution: {
        id: 'app.settings.about.license-attribution',
        defaultMessage: 'License & attribution',
    },
    attribution: {
        id: 'app.settings.about.attribution',
        defaultMessage:
            'Strawberry Launcher is a modified version of the open-source Modrinth codebase.',
    },
    notAffiliated: {
        id: 'app.settings.about.not-affiliated',
        defaultMessage:
            'Modrinth is a trademark of Rinth, Inc. Strawberry Launcher is not affiliated with or endorsed by Rinth, Inc.',
    },
    originalSource: {
        id: 'app.settings.about.original-source',
        defaultMessage: 'Original Modrinth source',
    },
})

const projectLinks = [
    {
        href: AxolotlBrandConfig.website,
        label: messages.projectWebsite,
        icon: GlobeIcon,
    },
    {
        href: AxolotlBrandConfig.supportUrl,
        label: messages.reportIssue,
        icon: IssuesIcon,
    },
]
</script>

<template>
    <div class="about-page flex flex-col gap-6">
        <section id="settings-target-about-product" tabindex="-1" class="about-panel">
            <div class="flex flex-col items-center gap-4">
                <div class="flex h-64 w-full items-center justify-center overflow-hidden rounded-xl">
                    <img
                        :src="strawberryLogo"
                        alt="Strawberry Launcher"
                        class="h-full w-auto object-contain"
                    />
                </div>
                <div class="min-w-0 text-center">
                    <h2 class="m-0 text-xl font-semibold text-[var(--color-text-primary)]">
                        {{
                            formatMessage(messages.productTitle, {
                                productName: AxolotlBrandConfig.productName,
                            })
                        }}
                    </h2>
                    <p class="m-0 mt-1 text-[var(--color-text-tertiary)]">
                        {{ formatMessage(messages.version, { version }) }}
                    </p>
                </div>
            </div>
            <p class="m-0 mt-3 text-center text-[var(--color-text-default)]">
                {{ formatMessage(messages.productDescription) }}
            </p>
        </section>

        <SettingsSection>
            <template #header>
                <h3
                    class="m-0 flex items-center gap-2 text-base font-semibold text-[var(--color-text-primary)]"
                >
                    <GlobeIcon class="size-5 text-[var(--color-text-tertiary)]" />
                    {{ formatMessage(messages.communitySupport) }}
                </h3>
            </template>
            <div class="grid gap-3 p-4 sm:grid-cols-2">
                <a
                    v-for="link in projectLinks"
                    :key="link.label.id"
                    :href="link.href"
                    target="_blank"
                    rel="noopener noreferrer"
                    class="flex min-w-0 items-center gap-3 rounded-xl bg-surface-4 p-4 transition-colors hover:bg-surface-5"
                >
                    <span
                        class="flex size-10 shrink-0 items-center justify-center rounded-xl bg-surface-2 text-[var(--color-text-primary)]"
                    >
                        <component :is="link.icon" class="size-6" />
                    </span>
                    <span class="min-w-0 flex-1 font-semibold text-[var(--color-text-primary)]">
                        {{ formatMessage(link.label) }}
                    </span>
                    <ExternalIcon class="size-5 shrink-0 text-[var(--color-text-tertiary)]" />
                </a>
            </div>
        </SettingsSection>

        <SettingsSection>
            <template #header>
                <h3
                    class="m-0 flex items-center gap-2 text-base font-semibold text-[var(--color-text-primary)]"
                >
                    <ScaleIcon class="size-5 text-[var(--color-text-tertiary)]" />
                    {{ formatMessage(messages.licenseAttribution) }}
                </h3>
            </template>
            <div class="flex flex-col gap-3 p-4">
                <p class="m-0 text-[var(--color-text-default)]">
                    {{ formatMessage(messages.attribution) }}
                </p>
                <p class="m-0 mt-2 text-sm text-[var(--color-text-tertiary)]">
                    {{ formatMessage(messages.notAffiliated) }}
                </p>
                <div class="mt-3 flex flex-wrap gap-2">
                    <a
                        href="https://github.com/modrinth/code"
                        target="_blank"
                        rel="noopener noreferrer"
                        class="inline-flex items-center gap-2 rounded-lg bg-surface-4 px-3 py-2 text-sm font-semibold text-[var(--color-text-primary)] transition-colors hover:bg-surface-5"
                    >
                        {{ formatMessage(messages.originalSource) }}
                        <ExternalIcon class="size-4 text-[var(--color-text-tertiary)]" />
                    </a>
                </div>
            </div>
        </SettingsSection>

        <div id="settings-target-about-replay-oobe" tabindex="-1" class="flex flex-wrap gap-2">
            <Button type="base" @click="replayOobe?.()">
                {{ formatMessage(messages.replayOobe) }}
            </Button>
        </div>
    </div>
</template>

<style scoped>
.about-panel {
    padding: 1.25rem;
    border: 1px solid var(--surface-4);
    border-radius: var(--radius-md);
    background: var(--surface-3);
}
</style>

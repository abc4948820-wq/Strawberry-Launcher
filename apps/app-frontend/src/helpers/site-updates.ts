// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

import { fetch as tauriFetch } from '@tauri-apps/plugin-http'

import type { UpdateChannel } from '@/helpers/settings'
import { getOS } from '@/helpers/utils.js'
import type { AppUpdate } from '@/providers/app-update'

const LAUNCHER_CONFIG_URL = 'https://simplemcserver.com/api/launcher/config'

export interface LauncherSiteConfig {
    release_status: string
    rc_status: string
    beta_status: string
    releaseVer: string
    rcVer: string
    betaVer: string
}

interface ParsedVersion {
    major: number
    minor: number
    patch: number
    prerelease: string
}

export async function fetchLauncherSiteConfig(): Promise<LauncherSiteConfig> {
    const response = await tauriFetch(LAUNCHER_CONFIG_URL, {
        headers: { Accept: 'application/json' },
    })
    if (!response.ok) {
        throw new Error(`Launcher config request failed (${response.status})`)
    }
    return (await response.json()) as LauncherSiteConfig
}

export function latestVersionForChannel(
    config: LauncherSiteConfig,
    channel: UpdateChannel,
): string {
    return channel === 'beta' ? config.betaVer : config.releaseVer
}

function parseVersion(value: string): ParsedVersion | null {
    const match = value
        .trim()
        .match(/^v?(\d+)\.(\d+)\.(\d+)(?:[-+\s](.+))?$/i)
    if (!match) {
        return null
    }

    return {
        major: Number(match[1]),
        minor: Number(match[2]),
        patch: Number(match[3]),
        prerelease: match[4]?.trim() ?? '',
    }
}

export function compareLauncherVersions(left: string, right: string): number {
    const a = parseVersion(left)
    const b = parseVersion(right)
    if (!a || !b) {
        return left.localeCompare(right, undefined, { numeric: true, sensitivity: 'base' })
    }

    for (const key of ['major', 'minor', 'patch'] as const) {
        if (a[key] !== b[key]) {
            return a[key] - b[key]
        }
    }

    if (a.prerelease && !b.prerelease) {
        return -1
    }
    if (!a.prerelease && b.prerelease) {
        return 1
    }
    return a.prerelease.localeCompare(b.prerelease, undefined, {
        numeric: true,
        sensitivity: 'base',
    })
}

/**
 * Checks the public website config used by simplemcserver.com. The signed
 * Tauri updater manifest is preferred when available; this is the fallback
 * for builds whose server only publishes launcher versions in the site
 * config. Site-detected updates open the download page instead of replacing
 * the installed binary automatically.
 */
export async function checkSiteLauncherUpdate(
    channel: UpdateChannel,
    currentVersion: string,
): Promise<AppUpdate | null> {
    const config = await fetchLauncherSiteConfig()
    const version = latestVersionForChannel(config, channel)
    if (!version || compareLauncherVersions(version, currentVersion) <= 0) {
        return null
    }

    const installMethod = (await getOS().catch(() => '')).startsWith('Windows')
        ? 'site'
        : 'manual'

    return {
        rid: -1,
        version,
        currentVersion,
        publishedAt: new Date(0).toISOString(),
        forceUpdate: false,
        installMethod,
    }
}

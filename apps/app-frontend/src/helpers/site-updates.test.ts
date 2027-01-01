// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

import { beforeEach, describe, expect, it, vi } from 'vitest'

import { checkSiteLauncherUpdate, siteInstallMethod } from './site-updates'

const mocks = vi.hoisted(() => ({
    invoke: vi.fn(),
    fetch: vi.fn(),
    getOS: vi.fn(),
}))

vi.mock('@tauri-apps/api/core', () => ({ invoke: mocks.invoke }))
vi.mock('@tauri-apps/plugin-http', () => ({ fetch: mocks.fetch }))
vi.mock('@/helpers/utils.js', () => ({ getOS: mocks.getOS }))

const config = {
    release_status: 'online',
    rc_status: 'maintenance',
    beta_status: 'maintenance',
    releaseVer: '1.14.0',
    rcVer: '1.0.0 RC',
    betaVer: '1.0.0 Beta',
}

describe('site launcher updates', () => {
    beforeEach(() => {
        vi.clearAllMocks()
        mocks.fetch.mockResolvedValue({
            ok: true,
            status: 200,
            json: async () => config,
        })
    })

    it('uses the detected Linux package for an in-app update', async () => {
        mocks.invoke.mockResolvedValue({
            supported: true,
            platform: 'linux',
            systemName: 'Ubuntu',
            systemVersion: '24.04',
            packageType: 'deb',
        })

        const update = await checkSiteLauncherUpdate('release', '1.13.1')

        expect(update).toMatchObject({
            version: '1.14.0',
            currentVersion: '1.13.1',
            installMethod: 'site',
        })
        expect(mocks.getOS).not.toHaveBeenCalled()
    })

    it('falls back to a manual update when the installation cannot replace itself', async () => {
        mocks.invoke.mockResolvedValue({
            supported: false,
            platform: 'linux',
            systemName: 'Arch Linux',
            systemVersion: '',
            packageType: null,
            reason: 'Install the official package',
        })

        const update = await checkSiteLauncherUpdate('release', '1.13.1')

        expect(update?.installMethod).toBe('manual')
    })

    it('keeps Windows in-app updates working with an older backend', async () => {
        mocks.invoke.mockRejectedValue(new Error('command unavailable'))
        mocks.getOS.mockResolvedValue('Windows')

        const update = await checkSiteLauncherUpdate('release', '1.13.1')

        expect(update?.installMethod).toBe('site')
    })

    it('does not offer updates that are not newer', async () => {
        const update = await checkSiteLauncherUpdate('release', '1.14.0')
        expect(update).toBeNull()
    })

    it('chooses the install method from a detected target', () => {
        expect(siteInstallMethod({ supported: true }, 'Linux')).toBe('site')
        expect(siteInstallMethod({ supported: false }, 'Linux')).toBe('manual')
        expect(siteInstallMethod(null, 'Windows')).toBe('site')
        expect(siteInstallMethod(null, 'Linux')).toBe('manual')
    })
})

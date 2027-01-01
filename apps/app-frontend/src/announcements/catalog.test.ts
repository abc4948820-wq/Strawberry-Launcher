// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

import { describe, expect, it } from 'vitest'

import { getAnnouncementByVersion, getAnnouncements } from './catalog'

describe('launcher release announcements', () => {
    it('includes the current release and the history from 1.11.6 onward', () => {
        for (const version of ['1.14.0', '1.13.1', '1.12.8', '1.12.7', '1.12.6', '1.11.6']) {
            expect(getAnnouncementByVersion(version)?.version).toBe(version)
        }
    })

    it('keeps the newest release first with an ISO publication date', () => {
        const announcements = getAnnouncements()
        expect(announcements[0]?.version).toBe('1.14.0')

        for (const announcement of announcements) {
            expect(announcement.publishedAt).toMatch(/^\d{4}-\d{2}-\d{2}$/)
        }
    })

    it('provides readable changes in both supported announcement locales', () => {
        for (const version of ['1.14.0', '1.13.1', '1.12.8', '1.12.7', '1.12.6', '1.11.6']) {
            const announcement = getAnnouncementByVersion(version)
            expect(announcement).toBeDefined()

            for (const changes of Object.values(announcement?.changes ?? {})) {
                for (const change of changes) {
                    expect(change['en-US'].trim().length).toBeGreaterThan(0)
                    expect(change['zh-CN'].trim().length).toBeGreaterThan(0)
                }
            }
        }
    })
})

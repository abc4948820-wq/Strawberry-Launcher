// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

import { mount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'

const mocks = vi.hoisted(() => ({
    startResizeDragging: vi.fn(),
}))

vi.mock('@tauri-apps/api/window', () => ({
    getCurrentWindow: () => ({
        startResizeDragging: mocks.startResizeDragging,
    }),
}))

import WindowResizeHandles from './WindowResizeHandles.vue'

describe('WindowResizeHandles', () => {
    beforeEach(() => {
        vi.clearAllMocks()
    })

    it('does not intercept pointer input when disabled', () => {
        const wrapper = mount(WindowResizeHandles, { props: { enabled: false } })
        expect(wrapper.find('.window-resize-handles').exists()).toBe(false)
    })

    it.each([
        ['North', 'North'],
        ['South', 'South'],
        ['East', 'East'],
        ['West', 'West'],
        ['NorthEast', 'NorthEast'],
        ['NorthWest', 'NorthWest'],
        ['SouthEast', 'SouthEast'],
        ['SouthWest', 'SouthWest'],
    ])('starts resizing from the %s edge', async (edge, direction) => {
        const wrapper = mount(WindowResizeHandles, { props: { enabled: true } })
        await wrapper.get(`.window-resize-${edge}`).trigger('mousedown')
        expect(mocks.startResizeDragging).toHaveBeenCalledWith(direction)
    })
})

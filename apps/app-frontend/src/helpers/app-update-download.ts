// SPDX-FileCopyrightText: 2026 Axolotl Team
// SPDX-License-Identifier: GPL-3.0-only

import { AxolotlBrandConfig } from '@/config'

/** Opens the checked release, including prereleases, instead of a site's default channel. */
export async function openManualAppUpdate(
    version: string,
    openUrl: (url: string) => Promise<void> | void,
): Promise<void> {
    await openUrl(`${AxolotlBrandConfig.website}launcher#download`)
}

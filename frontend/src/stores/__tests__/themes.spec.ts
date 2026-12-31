import { beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { fetchAddedThemes } from '@/services/themesApi'
import type { ThemeDefinition } from '@/themes/format'
import { APPLIED_THEME_KEY } from '@/utils/theme'
import { useUiSettingsStore } from '../settingsUi'
import { useThemesStore } from '../themes'

vi.mock('@/services/themesApi', () => ({ fetchAddedThemes: vi.fn<typeof fetchAddedThemes>() }))
const fetched = vi.mocked(fetchAddedThemes)

const sepia: ThemeDefinition = {
  id: 'sepia',
  name: 'Sepia',
  author: 'Someone',
  base: 'light',
  tokens: { '--color-bg': '#f4ecd8' },
}
const background = () => document.documentElement.style.getPropertyValue('--color-bg')

describe('useThemesStore', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    fetched.mockReset().mockResolvedValue([sepia])
  })

  it('adds the themes of the installation, asked for once', async () => {
    const themes = useThemesStore()
    await Promise.all([themes.load(), themes.load()])

    expect(themes.find('sepia')).toEqual(sepia)
    expect(fetched).toHaveBeenCalledOnce()
  })

  it('keeps the theme that ships with the app when a file takes its name', async () => {
    fetched.mockResolvedValue([{ ...sepia, id: 'racing-green' }])
    const themes = useThemesStore()
    await themes.load()

    expect(themes.themes.filter((theme) => theme.id === 'racing-green')).toHaveLength(1)
    expect(themes.find('racing-green')!.name).toBe('Racing Green')
  })

  it('tries again after a failed request', async () => {
    fetched.mockRejectedValueOnce(new TypeError('Failed to fetch'))
    const themes = useThemesStore()
    await themes.load()
    await themes.load()

    expect(themes.find('sepia')).not.toBeNull()
  })

  it('asks for them as soon as the settings name one, and only then', async () => {
    const settings = useUiSettingsStore()
    settings.theme = 'racing-green'
    await nextTick()
    expect(fetched).not.toHaveBeenCalled()

    settings.theme = 'sepia'
    await vi.waitFor(() => expect(background()).toBe('#f4ecd8'))
    expect(settings.effectiveTheme).toBe('light')
  })

  it('shows the last one used before the answer is in, and without a connection', async () => {
    localStorage.setItem('garagestack-settings-ui', JSON.stringify({ theme: 'sepia' }))
    localStorage.setItem(APPLIED_THEME_KEY, JSON.stringify(sepia))
    fetched.mockRejectedValue(new TypeError('Failed to fetch'))

    useUiSettingsStore()
    expect(background()).toBe('#f4ecd8')
    await nextTick()
    expect(background()).toBe('#f4ecd8')
  })
})

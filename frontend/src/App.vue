<script setup lang="ts">
import '@/assets/notifications.css'
import '@/assets/demo.css'
import { computed, nextTick, ref, watch, onBeforeUnmount, defineAsyncComponent } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useAuthStore } from '@/stores/auth'
import { dropPushSubscription } from '@/composables/usePush'
import { useConnection } from '@/composables/useConnection'
import { useVehicleStore } from '@/stores/vehicle'
import AccountModal from '@/components/AccountModal.vue'
import AppMeta from '@/components/AppMeta.vue'
import BrandLogo from '@/components/BrandLogo.vue'
import SettingsButton from '@/components/SettingsButton.vue'
import SidebarStatus from '@/components/SidebarStatus.vue'
import UserAvatar from '@/components/UserAvatar.vue'
import NotificationPanel from '@/components/NotificationPanel.vue'
import CountBadge from '@/components/CountBadge.vue'
import DemoBanner from '@/components/DemoBanner.vue'
import PwaInstallModal from '@/components/PwaInstallModal.vue'
import VehicleSwitcher from '@/components/VehicleSwitcher.vue'
import RefreshBar from '@/components/RefreshBar.vue'

const DemoControlsModal = defineAsyncComponent(() => import('@/components/DemoControlsModal.vue'))
import { useNotifications, prependNotification } from '@/composables/useNotifications'
import { useBrowserNotifications } from '@/composables/useBrowserNotifications'
import { useSignalR } from '@/composables/useSignalR'
import { useGatewayStatus } from '@/composables/useGatewayStatus'
import { useClimateRunStore } from '@/stores/climateRun'
import { useSettledAvailability } from '@/composables/useSettledAvailability'
import { useFavicon } from '@/composables/useFavicon'
import { usePageTitle } from '@/composables/usePageTitle'
import { useScreenWakeLock } from '@/composables/useScreenWakeLock'
import { usePhoneGpsRecorder } from '@/composables/usePhoneGpsRecorder'
import { useVehicleNotificationTidy } from '@/composables/useVehicleNotificationTidy'
import { usePushAfterSignIn } from '@/composables/usePushAfterSignIn'
import { useEscapeKey } from '@/composables/useEscapeKey'
import { useDialogFocus } from '@/composables/useDialogFocus'
import { useHideOnScroll } from '@/composables/useHideOnScroll'
import { useMediaQuery } from '@/composables/useMediaQuery'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { PHONE_MEDIA_QUERY } from '@/utils/viewport'
import { useAvatarPaint } from '@/composables/useAvatarPaint'
import { THEME_EFFECT_PARTS } from '@/themes/effects'
import { mayPlugIn } from '@/utils/vehicleType'

const isDemoMode = import.meta.env.VITE_DEMO_MODE === 'true'
const demoControlsOpen = ref(false)
const accountOpen = ref(false)

const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
useAvatarPaint(() => auth.username)
// The log viewer reads the server's log files as they are: nothing of it is saved for offline use,
// so its menu entry is not offered without the server.
const connection = useConnection()
const vehicleStore = useVehicleStore()
const vehicleStatus = computed(() => vehicleStore.currentStatus)
// A plain hybrid never charges from a plug, so its menu has no charge history.
const showsChargeHistory = computed(() => mayPlugIn(vehicleStore.effectiveVehicleType))

// A car flips to offline for a minute or so whenever a few polls in a row fail, which while
// driving is any stretch of weak signal: the app only says so once it lasts.
const isAvailable = useSettledAvailability(
  () => vehicleStatus.value?.isAvailable,
  () => vehicleStore.activeVehicle?.id,
)
// A gateway that cannot sign in to MG gets nothing from any car: that, not the car, is the news.
const gateway = useGatewayStatus()
const climateRun = useClimateRunStore()
const gatewaySignedOut = computed(() => gateway.signedIn.value === false)

const {
  notifications,
  unreadCount,
  panelOpen,
  loading,
  fetchError: notificationFetchError,
  actionError: notificationActionError,
  fetchNotifications,
  togglePanel,
  closePanel,
  archiveNotification,
  archiveAllNotifications,
  deleteNotification,
  deleteAllNotifications,
} = useNotifications()

// The unread badge is visible text inside both notification buttons, so their names carry the
// count as well: a screen reader announces it (the badge itself is hidden from them, or it would
// be read twice), and someone using voice control can say what they see.
const notificationsLabel = computed(() =>
  unreadCount.value > 0
    ? t('notifications.titleUnread', { count: unreadCount.value })
    : t('notifications.title'),
)

const vehicleId = computed(() => vehicleStore.activeVehicle?.id ?? null)

const availabilityToast = ref<'online' | 'offline' | null>(null)
let toastTimer: ReturnType<typeof setTimeout> | null = null

watch(isAvailable, (now, prev) => {
  if (prev === null || now === null) return
  if (now === prev) return
  if (toastTimer) clearTimeout(toastTimer)
  availabilityToast.value = now ? 'online' : 'offline'
  toastTimer = setTimeout(() => {
    availabilityToast.value = null
  }, 5000)
})

onBeforeUnmount(() => {
  if (toastTimer) clearTimeout(toastTimer)
})

useFavicon()
usePageTitle()
useScreenWakeLock()
usePhoneGpsRecorder()
// Per-car notification types follow the cars on the account.
useVehicleNotificationTidy()
usePushAfterSignIn()
const browserNotifications = useBrowserNotifications()

const {
  connected: signalRConnected,
  start: startSignalR,
  stop: stopSignalR,
} = useSignalR({
  onTelemetryUpdated: (snapshot) => vehicleStore.applyLiveStatus(snapshot),
  onNotificationReceived: (notification) => {
    prependNotification(notification)
    void browserNotifications.show(notification)
  },
  onTripCompleted: () => vehicleStore.notifyTripCompleted(),
  onCommandResult: (result) => vehicleStore.applyCommandResult(result),
  onGatewayStatus: (status) => gateway.apply(status),
  onClimateRunChanged: (id) => climateRun.onChanged(id),
  // Telemetry that arrived while the connection was down never reached this page.
  onReconnected: () => {
    if (vehicleStore.activeVin) void vehicleStore.fetchStatus(vehicleStore.activeVin)
    if (vehicleStore.activeVehicle) climateRun.onChanged(vehicleStore.activeVehicle.id)
    void gateway.refresh()
  },
})

// Only show "paused" once we've actually attempted a connection, not during the
// brief window before startSignalR() is first called.
const signalRAttempted = ref(false)

// The connection follows both the vehicle and the session: the vehicle store keeps its data
// across a logout, so watching the vehicle id alone would never restart live updates after
// signing back in within the same tab. start() closes any existing connection first.
// Immediate: a page that opens on the car this browser saved has the vehicle and the session from
// the start, and the vehicle list then names the same car again, so neither would ever change.
watch(
  [vehicleId, () => auth.isAuthenticated],
  ([id, authenticated]) => {
    if (id && authenticated) {
      signalRAttempted.value = true
      startSignalR(id)
      void gateway.refresh()
    } else if (!authenticated) {
      signalRAttempted.value = false
      stopSignalR()
    }
  },
  { immediate: true },
)

const isInitialLoading = computed(() => vehicleStore.loading && !vehicleStore.currentStatus)

const menuOpen = ref(false)
// The sign-in page and a live trip link stand on their own, without the app around them.
const isBareRoute = computed(() => route.meta.bare === true)
const mainContent = ref<HTMLElement | null>(null)

function toggleMenu() {
  menuOpen.value = !menuOpen.value
}

function closeMenu() {
  menuOpen.value = false
}

// The route watcher below closes the menu after a navigation, but a link to the page already open
// navigates nowhere: tapping the brand on the dashboard, or the current page's entry, left the
// drawer open. Any link in it closes it now.
function closeMenuOnLink(event: MouseEvent) {
  if (event.target instanceof Element && event.target.closest('a')) closeMenu()
}

// The phone's menu is a dialog while it is open: focus moves into it, Tab stays inside, and on
// closing focus goes back to the button that opened it (the menu button, or More). Escape closes
// it.
const sidebar = ref<HTMLElement | null>(null)
useDialogFocus(sidebar, () => menuOpen.value)
useEscapeKey(() => menuOpen.value, closeMenu)

// The menu is a dialog on a phone only. Turned or widened past one with the menu open (a large
// phone on its side, a foldable opened), it would keep Tab inside the menu beside the page.
const isPhone = useMediaQuery(PHONE_MEDIA_QUERY)
watch(isPhone, (phone) => {
  if (!phone) closeMenu()
})

// How a phone gets around (Settings > General): the menu button in the top bar, or the bar along
// the bottom with the main pages and More, which opens the rest of the menu as a sheet.
const uiSettings = useUiSettingsStore()
const themeEffect = computed(() => {
  const effect = uiSettings.colorTheme?.effect
  return effect ? THEME_EFFECT_PARTS[effect] : null
})
const bottomBar = computed(() => uiSettings.phoneNavigation === 'bar')

// The bar's pages, in the menu's order, with names short enough for a fifth of a narrow screen.
const BAR_PAGES = [
  { to: '/', icon: 'gauge-high', label: 'nav.bar.dashboard' },
  { to: '/statistics', icon: 'chart-line', label: 'nav.bar.statistics' },
  { to: '/map', icon: 'map', label: 'nav.bar.map' },
  { to: '/trip-log', icon: 'book', label: 'nav.bar.tripLog' },
] as const

// The pages only the menu has: while one of them is open, More is marked in their place.
const MENU_ONLY_PAGES: readonly unknown[] = ['chargeHistory', 'planner', 'logs']
const onMenuOnlyPage = computed(() => MENU_ONLY_PAGES.includes(route.name))

// The bar steps out of the way while the page is scrolled down, and back as it is scrolled up.
// Not while its sheet is open: More closes it again.
const bottomBarHidden = useHideOnScroll(mainContent, () => bottomBar.value && !menuOpen.value)

async function logout() {
  accountOpen.value = false
  await stopSignalR()
  // Not waited for: on a poor connection the server is told in its own time.
  void auth.logout(dropPushSubscription)
  // loggedOut tells the login page this was deliberate, so OIDC auto-login does not
  // immediately sign the user back in through the provider's still-valid session.
  await router.replace({ name: 'login', query: { loggedOut: '1' } })
}

// The page itself takes the focus on a navigation, as a page load would have it: a screen reader
// starts at its heading, Tab at its first control and the arrow keys scroll it, rather than going on
// from a link in the menu. After the menu, closing, has given the focus back to its button.
function focusPage() {
  mainContent.value?.focus({ preventScroll: true })
}

let arrived = route.matched.length > 0
watch(
  () => route.path,
  async () => {
    menuOpen.value = false
    mainContent.value?.scrollTo({ top: 0 })
    // The first page is a page load already, with the menu still ahead of Tab.
    const first = !arrived
    arrived = true
    if (first) return
    await nextTick()
    // A dialog the new page opened at once keeps it.
    if (!document.activeElement?.closest('[role="dialog"]')) focusPage()
  },
)
</script>

<template>
  <!-- What the chosen theme draws behind every page. -->
  <component :is="themeEffect.backdrop" v-if="themeEffect" />

  <RouterView v-if="isBareRoute" />

  <div
    v-else
    class="app-layout"
    :class="{ 'has-demo-banner': isDemoMode, 'app-layout--bottom-bar': bottomBar }"
  >
    <!-- First in the page, and out of sight until Tab gets there: past the menu in one press. -->
    <a href="#page" class="skip-link btn btn-primary" @click.prevent="focusPage">{{
      t('nav.skipToPage')
    }}</a>
    <DemoBanner v-if="isDemoMode" />

    <!-- Mobile topbar -->
    <header class="mobile-topbar">
      <!-- With the bottom bar, More opens the menu instead. -->
      <button
        v-if="!bottomBar"
        class="hamburger"
        aria-controls="app-sidebar"
        :aria-expanded="menuOpen"
        :aria-label="t('nav.menuLabel')"
        @click="toggleMenu"
      >
        <font-awesome-icon :icon="menuOpen ? 'xmark' : 'bars'" />
      </button>
      <!-- The page's heading, info button and caption, which ViewHeader moves here on a phone. -->
      <div id="mobile-topbar-title" class="mobile-topbar__title" />
      <div class="mobile-topbar__actions">
        <!-- The page's own buttons, which ViewHeader moves here on a phone. -->
        <div id="mobile-topbar-page-actions" class="mobile-topbar__slot" />
        <button class="notif-bell" :aria-label="notificationsLabel" @click="togglePanel">
          <font-awesome-icon icon="bell" />
          <CountBadge :count="unreadCount" alert corner />
        </button>
      </div>
    </header>
    <!-- Fresh data on its way, as long as the menu's Refresh turns for it. Outside the top bar, which
         the open menu's backdrop covers. -->
    <RefreshBar :active="vehicleStore.refreshing" />

    <!-- Backdrop (phone only), behind the open menu -->
    <div v-if="menuOpen" class="sidebar-backdrop" @click="closeMenu" />

    <!-- Sidebar + main body (fills the space between the top bar and the bottom bar) -->
    <div class="app-body">
      <!-- Sidebar / drawer -->
      <!-- On a desktop the menu beside the page; on a phone the drawer the menu button opens, or
           the sheet More opens. -->
      <nav
        id="app-sidebar"
        ref="sidebar"
        tabindex="-1"
        class="sidebar"
        :class="{ 'sidebar--open': menuOpen }"
        :aria-label="t('nav.menuLabel')"
        @click="closeMenuOnLink"
      >
        <RouterLink to="/" class="sidebar-brand">
          <BrandLogo />
        </RouterLink>
        <ul class="sidebar-nav">
          <li class="sidebar-nav__in-bar">
            <RouterLink to="/" active-class="active">
              <font-awesome-icon icon="gauge-high" />
              <span>{{ t('nav.dashboard') }}</span>
            </RouterLink>
          </li>
          <li class="sidebar-nav__in-bar">
            <RouterLink to="/statistics" active-class="active">
              <font-awesome-icon icon="chart-line" />
              <span>{{ t('nav.statistics') }}</span>
            </RouterLink>
          </li>
          <li class="sidebar-nav__in-bar">
            <RouterLink to="/map" active-class="active">
              <font-awesome-icon icon="map" />
              <span>{{ t('nav.map') }}</span>
            </RouterLink>
          </li>
          <li class="sidebar-nav__in-bar">
            <RouterLink to="/trip-log" active-class="active">
              <font-awesome-icon icon="book" />
              <span>{{ t('nav.tripLog') }}</span>
            </RouterLink>
          </li>
          <li v-if="showsChargeHistory">
            <RouterLink to="/charge-history" active-class="active">
              <font-awesome-icon icon="plug-circle-bolt" />
              <span>{{ t('nav.chargeHistory') }}</span>
            </RouterLink>
          </li>
          <li>
            <RouterLink to="/planner" active-class="active">
              <font-awesome-icon icon="calendar-check" />
              <span>{{ t('nav.planner') }}</span>
            </RouterLink>
          </li>
          <li v-if="connection.reachable">
            <RouterLink to="/logs" active-class="active">
              <font-awesome-icon icon="file-lines" />
              <span>{{ t('nav.logs') }}</span>
            </RouterLink>
          </li>
        </ul>

        <div class="sidebar-footer">
          <VehicleSwitcher />
          <div
            v-if="signalRAttempted && !signalRConnected"
            class="sidebar-online-status sidebar-online-status--offline"
          >
            <font-awesome-icon icon="triangle-exclamation" aria-hidden="true" />
            <span class="sidebar-footer__text">{{ t('common.liveUpdatesPaused') }}</span>
          </div>
          <div v-if="isInitialLoading" class="sidebar-timestamp">
            <span class="skeleton skeleton--icon" />
            <span class="skeleton skeleton--text skeleton--text-md" />
          </div>
          <!-- The car's connection, Refresh and the data's age, each opening its details. -->
          <SidebarStatus
            v-else
            :available="isAvailable"
            :gateway-signed-out="gatewaySignedOut"
            :live-updates="signalRAttempted ? signalRConnected : null"
          />
          <button
            v-if="isDemoMode"
            class="sidebar-action sidebar-demo-btn"
            :class="{ 'is-active': demoControlsOpen }"
            @click="demoControlsOpen = !demoControlsOpen"
          >
            <font-awesome-icon :icon="['fas', 'flask']" />
            <span>{{ t('demo.controlPanel') }}</span>
          </button>
          <component :is="themeEffect.menu" v-if="themeEffect?.menu" />
          <button
            class="sidebar-action sidebar-notif-btn"
            :aria-label="notificationsLabel"
            @click="togglePanel"
          >
            <font-awesome-icon icon="bell" />
            <span>{{ t('notifications.title') }}</span>
            <CountBadge :count="unreadCount" alert />
          </button>

          <SettingsButton />
          <!-- Who is signed in; opens the account, where Log out is. -->
          <button
            type="button"
            class="sidebar-action sidebar-account-btn"
            :title="auth.username"
            :aria-label="t('account.open', { name: auth.username })"
            @click="accountOpen = true"
          >
            <UserAvatar :name="auth.username" />
            <span class="sidebar-account-btn__name">{{ auth.username }}</span>
          </button>
          <AppMeta />
        </div>
      </nav>

      <main id="page" ref="mainContent" class="main-content" tabindex="-1">
        <!-- Keyed on the user's switches of car, so the page mounts afresh and loads the new car.
             Not on the VIN itself: that arrives after a sign-in and would mount every page twice. -->
        <RouterView v-slot="{ Component }">
          <component :is="Component" :key="vehicleStore.switchCount" />
        </RouterView>
      </main>
    </div>

    <!-- The main pages, one tap away at the bottom of a phone's screen where a thumb reaches; More
         opens the rest of the menu. Only when chosen in the settings, and hidden on a larger
         screen, where the sidebar has them all. -->
    <nav
      v-if="bottomBar"
      class="bottom-nav"
      :class="{ 'bottom-nav--hidden': bottomBarHidden }"
      :aria-label="t('nav.mainLabel')"
    >
      <RouterLink
        v-for="page in BAR_PAGES"
        :key="page.to"
        :to="page.to"
        class="bottom-nav__item"
        active-class="active"
      >
        <font-awesome-icon :icon="page.icon" class="bottom-nav__icon" />
        <span class="bottom-nav__label">{{ t(page.label) }}</span>
      </RouterLink>
      <button
        type="button"
        class="bottom-nav__item bottom-nav__more"
        :class="{ active: onMenuOnlyPage }"
        aria-controls="app-sidebar"
        :aria-expanded="menuOpen"
        @click="toggleMenu"
      >
        <font-awesome-icon icon="ellipsis" class="bottom-nav__icon" />
        <span class="bottom-nav__label">{{ t('nav.more') }}</span>
      </button>
    </nav>

    <!-- Always there, so a screen reader announces the toast when it appears inside. -->
    <div role="status" aria-live="polite">
      <Transition name="availability-toast">
        <div
          v-if="availabilityToast"
          class="availability-toast"
          :class="`availability-toast--${availabilityToast}`"
        >
          <font-awesome-icon
            :icon="availabilityToast === 'online' ? 'wifi' : 'triangle-exclamation'"
          />
          {{ availabilityToast === 'online' ? t('vehicle.wentOnline') : t('vehicle.wentOffline') }}
        </div>
      </Transition>
    </div>

    <NotificationPanel
      :open="panelOpen"
      :notifications="notifications"
      :loading="loading"
      :fetch-error="notificationFetchError"
      :action-error="notificationActionError"
      @retry="fetchNotifications"
      @close="closePanel"
      @archive="archiveNotification"
      @archive-all="archiveAllNotifications"
      @delete="deleteNotification"
      @delete-all="deleteAllNotifications"
    />

    <DemoControlsModal
      v-if="isDemoMode"
      :open="demoControlsOpen"
      @close="demoControlsOpen = false"
    />
    <AccountModal :open="accountOpen" @close="accountOpen = false" @logout="logout" />
    <PwaInstallModal />
  </div>
</template>

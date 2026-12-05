<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import UserAvatar from './UserAvatar.vue'
import AvatarColorPicker from './AvatarColorPicker.vue'
import { useAuthStore } from '@/stores/auth'
import { useConnection } from '@/composables/useConnection'
import { useSettingsDialog } from '@/composables/useSettingsDialog'
import { useTwoTapConfirm } from '@/composables/useTwoTapConfirm'
import { formatDateTime } from '@/utils/format'
import { AUTHENTICATION_URL } from '@/utils/projectLinks'

// What the menu's account button opens: who is signed in and how, until when, any weakness in how
// sign-in is set up, the avatar's colour, and the ways out: this device, or every other one.
// GarageStack keeps no profile of its own, so the name and the password are the deployment's or
// the identity provider's, and are not changed here.

const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: []; logout: [] }>()

const { t } = useI18n()
const auth = useAuthStore()
const connection = useConnection()
const settingsDialog = useSettingsDialog()
const { armed, tap, disarm } = useTwoTapConfirm<'others'>()

type SignOutOthersState = 'idle' | 'working' | 'done' | 'failed'
const signOutOthersState = ref<SignOutOthersState>('idle')

watch(
  () => props.open,
  (open) => {
    if (!open) {
      disarm()
      signOutOthersState.value = 'idle'
      return
    }
    // How the session signed in comes from the server: asked again on each opening, which also
    // covers a sign-in made on this page since it loaded.
    if (connection.reachable) void auth.verifySession()
  },
  { immediate: true },
)

const methodText = computed(() => {
  if (auth.signInMethod === 'oidc') return auth.providerName || t('account.methodProvider')
  if (auth.signInMethod === 'password') return t('account.methodPassword')
  return null
})

const endsAt = computed(() => (auth.expiresAtUtc ? formatDateTime(auth.expiresAtUtc) : null))

const signOutOthersResult = computed(() => {
  if (signOutOthersState.value === 'done') return t('account.othersSignedOut')
  if (signOutOthersState.value === 'failed') return t('account.signOutOthersFailed')
  return ''
})

async function signOutOthers() {
  if (!tap('others')) return
  signOutOthersState.value = 'working'
  try {
    await auth.signOutOtherDevices()
    signOutOthersState.value = 'done'
  } catch {
    signOutOthersState.value = 'failed'
  }
}

function openAccessSettings() {
  emit('close')
  settingsDialog.open('data')
}
</script>

<template>
  <DetailModal :title="t('account.title')" :open="open" @close="emit('close')">
    <div class="account-summary">
      <UserAvatar :name="auth.username" large />
      <span class="account-summary__name">{{ auth.username }}</span>
    </div>

    <section class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('account.sessionSection') }}</div>
      <div class="detail-list">
        <DetailListItem
          v-if="methodText"
          icon="key"
          :label="t('account.signInMethod')"
          :value="methodText"
        />
        <DetailListItem
          v-if="endsAt"
          icon="clock"
          :label="t('account.sessionEnds')"
          :value="endsAt"
        />
      </div>
      <p v-if="connection.reachable" class="detail-modal__hint">
        {{ t('account.signOutOthersHint') }}
      </p>
    </section>

    <section v-if="auth.notices.length" class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('account.securitySection') }}</div>
      <p v-for="notice in auth.notices" :key="notice" class="account-notice">
        <font-awesome-icon icon="triangle-exclamation" class="account-notice__icon" />
        <span>{{ t(`account.notices.${notice}`) }}</span>
      </p>
      <p class="detail-modal__hint">
        <a :href="AUTHENTICATION_URL" target="_blank" rel="noopener">{{
          t('account.noticesHelp')
        }}</a>
      </p>
    </section>

    <section class="detail-modal__section">
      <AvatarColorPicker :name="auth.username" />
    </section>

    <section v-if="connection.reachable" class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('account.accessSection') }}</div>
      <p class="detail-modal__hint account-access__hint">{{ t('account.accessHint') }}</p>
      <button type="button" class="btn btn-outline-secondary btn-sm" @click="openAccessSettings">
        <font-awesome-icon icon="key" />
        {{ t('account.manageAccess') }}
      </button>
    </section>

    <!-- The two ways out: every other device (red, as it reaches further), or this one. -->
    <template #footer>
      <span
        class="account-footer__status text-sm"
        :class="signOutOthersState === 'failed' ? 'text-danger' : 'text-muted'"
        role="status"
        >{{ signOutOthersResult }}</span
      >
      <button
        v-if="connection.reachable"
        type="button"
        class="btn btn-danger"
        :disabled="signOutOthersState === 'working'"
        @click="signOutOthers"
      >
        <font-awesome-icon icon="arrow-right-from-bracket" />
        {{ armed ? t('account.confirmSignOutOthers') : t('account.signOutOthers') }}
      </button>
      <button type="button" class="btn btn-warning" @click="emit('logout')">
        <font-awesome-icon icon="arrow-right-from-bracket" />
        {{ t('auth.logout') }}
      </button>
    </template>
  </DetailModal>
</template>

<script setup lang="ts">
import '@/assets/login.css'
import { computed, onMounted, ref } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { ApiError } from '@/services/apiCore'
import { oidcLoginUrl } from '@/services/authApi'
import { redirectTo } from '@/utils/navigation'
import { delay } from '@/utils/async'
import { useAuthStore } from '@/stores/auth'
import type { AuthConfigResponse } from '@/services/authApi'
import SettingsToggle from '@/components/SettingsToggle.vue'
import BrandLogo from '@/components/BrandLogo.vue'

const { t } = useI18n()
const router = useRouter()
const route = useRoute()
const auth = useAuthStore()

const username = ref('')
const password = ref('')
const rememberMe = ref(false)
const submitting = ref(false)
const errorText = ref<string | null>(null)
const loadingConfig = ref(true)
const redirecting = ref(false)
// The API could not be reached at all, as opposed to answering "nothing is configured".
const unreachable = ref(false)

const config = computed(() => auth.config)
const providerName = computed(() => config.value?.oidcProviderName ?? 'SSO')
// The API answered and offers nothing to sign in with: a configuration problem, not a hiccup.
const noSignInMethod = computed(
  () =>
    !loadingConfig.value &&
    !unreachable.value &&
    !config.value?.oidcEnabled &&
    !config.value?.passwordLoginEnabled,
)

// Where to land after signing in. Only same-origin paths are accepted here, and the API applies
// the same rule again to the value that comes back from the identity provider.
const redirectTarget = computed(() => {
  const target = route.query.redirect
  return typeof target === 'string' && target.startsWith('/') && !target.startsWith('//')
    ? target
    : '/'
})

// Set by the API when it sends a failed sign-in back to this page.
const signInError = computed(() =>
  typeof route.query.error === 'string' ? route.query.error : null,
)

// After an explicit logout the page must stay put: auto-login would otherwise sign the user
// straight back in through the provider's still-valid session.
const justLoggedOut = computed(() => route.query.loggedOut === '1')

const oidcUrl = computed(() => oidcLoginUrl(redirectTarget.value))

async function startOidcLogin() {
  redirecting.value = true
  // A session a sign-out left behind ends first, or giving up at the provider would bring it back.
  // Left standing, it would take the provider's new session with it once the server answers.
  if (!(await auth.finishLogout())) {
    redirecting.value = false
    errorText.value = t('auth.apiUnreachable')
    return
  }
  redirectTo(oidcUrl.value)
}

// A stack that has just been started answers nothing for a few seconds, and a login page that
// gave up on the first try would sit there telling the user to check their API. Retry a few
// times, then leave it to the button.
const CONFIG_RETRIES = 3
const CONFIG_RETRY_DELAY_MS = 1_000

async function loadSignInMethods(retries = CONFIG_RETRIES): Promise<AuthConfigResponse | null> {
  loadingConfig.value = true
  let cfg = await auth.ensureConfig()

  for (let attempt = 0; cfg === null && attempt < retries; attempt++) {
    await delay(CONFIG_RETRY_DELAY_MS)
    cfg = await auth.ensureConfig()
  }

  unreachable.value = cfg === null
  loadingConfig.value = false
  return cfg
}

onMounted(async () => {
  const cfg = await loadSignInMethods()

  if (signInError.value) {
    errorText.value =
      signInError.value === 'access_denied' ? t('auth.accessDenied') : t('auth.ssoFailed')
    return
  }

  if (cfg?.oidcEnabled && cfg.oidcAutoLogin && !justLoggedOut.value) {
    startOidcLogin()
  }
})

async function submitLogin() {
  if (submitting.value) return

  submitting.value = true
  errorText.value = null

  try {
    await auth.login(username.value, password.value, rememberMe.value)
    // A page the API serves itself, such as the API reference, is not one of this app's routes:
    // only a full page load reaches it.
    if (redirectTarget.value.startsWith('/api/')) redirectTo(redirectTarget.value)
    else await router.replace(redirectTarget.value)
  } catch (err) {
    if (err instanceof ApiError && err.status === 401) {
      errorText.value = t('auth.invalidCredentials')
    } else if (err instanceof ApiError && err.status === 429) {
      errorText.value = t('auth.tooManyAttempts')
    } else {
      errorText.value = t('auth.loginFailed')
    }
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <main class="login-page">
    <h1 class="visually-hidden">{{ t('auth.login') }}</h1>
    <section class="login-card" :aria-label="t('auth.formLabel')">
      <div class="login-card__brand">
        <BrandLogo tile class="login-card__logo">
          <span class="login-card__subtitle">{{ t('auth.subtitle') }}</span>
        </BrandLogo>
      </div>

      <div v-if="loadingConfig" class="login-status" role="status">
        <font-awesome-icon icon="spinner" spin />
        <span>{{ t('common.loading') }}</span>
      </div>

      <template v-else>
        <div v-if="errorText" class="login-error" role="alert">
          <font-awesome-icon icon="triangle-exclamation" />
          <span>{{ errorText }}</span>
        </div>
        <div v-else-if="justLoggedOut" class="login-note" role="status">
          <font-awesome-icon icon="circle-info" />
          <span>{{ t('auth.loggedOut') }}</span>
        </div>

        <a
          v-if="config?.oidcEnabled"
          class="btn btn-primary login-submit login-sso"
          :href="oidcUrl"
          data-testid="oidc-login"
          @click.exact.prevent="startOidcLogin"
        >
          <font-awesome-icon
            :icon="redirecting ? 'spinner' : 'arrow-right-to-bracket'"
            :spin="redirecting"
          />
          <span>{{
            redirecting
              ? t('auth.redirecting', { provider: providerName })
              : t('auth.signInWith', { provider: providerName })
          }}</span>
        </a>

        <div v-if="config?.oidcEnabled && config?.passwordLoginEnabled" class="login-divider">
          <span>{{ t('auth.or') }}</span>
        </div>

        <form
          v-if="config?.passwordLoginEnabled"
          class="login-card__form"
          @submit.prevent="submitLogin"
        >
          <div class="login-field">
            <div class="login-field__input-wrap">
              <span class="login-field__icon"><font-awesome-icon icon="user" /></span>
              <input
                id="username"
                v-model="username"
                class="login-field__input"
                type="text"
                :aria-label="t('auth.username')"
                :placeholder="t('auth.username')"
                autocomplete="username"
                autofocus
                required
              />
            </div>
          </div>

          <div class="login-field">
            <div class="login-field__input-wrap">
              <span class="login-field__icon"><font-awesome-icon icon="lock" /></span>
              <input
                id="password"
                v-model="password"
                class="login-field__input"
                type="password"
                :aria-label="t('auth.password')"
                :placeholder="t('auth.password')"
                autocomplete="current-password"
                required
              />
            </div>
          </div>

          <SettingsToggle
            v-model="rememberMe"
            class="login-remember"
            input-id="remember-me"
            :label="t('auth.rememberMe')"
            :desc="t('auth.rememberMeDesc')"
          />

          <button class="btn btn-primary login-submit" type="submit" :disabled="submitting">
            <font-awesome-icon v-if="submitting" icon="spinner" spin />
            <span>{{ submitting ? t('auth.loggingIn') : t('auth.login') }}</span>
          </button>
        </form>

        <div v-if="noSignInMethod" class="login-note login-note--warning" role="alert">
          <font-awesome-icon icon="triangle-exclamation" />
          <span>{{ t('auth.noSignInMethod') }}</span>
        </div>

        <div v-else-if="unreachable" class="login-note login-note--warning" role="alert">
          <font-awesome-icon icon="triangle-exclamation" />
          <span>{{ t('auth.apiUnreachable') }}</span>
          <button
            type="button"
            class="btn btn-sm btn-outline-secondary"
            data-testid="config-retry"
            @click="loadSignInMethods(0)"
          >
            {{ t('common.retry') }}
          </button>
        </div>
      </template>
    </section>
  </main>
</template>

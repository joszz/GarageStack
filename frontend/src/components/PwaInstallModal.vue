<script setup lang="ts">
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { usePwaInstall } from '@/composables/usePwaInstall'
import { useEscapeKey } from '@/composables/useEscapeKey'
import { useDialogFocus } from '@/composables/useDialogFocus'

const { t } = useI18n()
const { modalVisible, install, dismiss } = usePwaInstall()

const neverShow = ref(false)

function onDismiss() {
  dismiss(neverShow.value)
}

// Escape is "not now", like a click outside the dialog.
useEscapeKey(() => modalVisible.value, onDismiss)

const dialog = ref<HTMLElement | null>(null)
useDialogFocus(dialog, () => modalVisible.value)
</script>

<template>
  <Teleport to="body">
    <Transition name="modal">
      <div v-if="modalVisible" class="detail-modal-backdrop" @click.self="onDismiss">
        <div
          ref="dialog"
          class="detail-modal pwa-install-modal"
          tabindex="-1"
          role="dialog"
          :aria-modal="true"
          :aria-label="t('pwa.install.title')"
        >
          <div class="pwa-install-modal__icon" aria-hidden="true">
            <img src="/pwa-192x192.png" :alt="t('pwa.install.iconAlt')" />
          </div>

          <div class="pwa-install-modal__content">
            <h2 class="pwa-install-modal__title">{{ t('pwa.install.title') }}</h2>
            <p class="pwa-install-modal__desc">{{ t('pwa.install.description') }}</p>

            <ul class="pwa-install-modal__features">
              <li>
                <font-awesome-icon icon="bolt" class="pwa-install-modal__feature-icon" />
                {{ t('pwa.install.featureQuickStart') }}
              </li>
              <li>
                <font-awesome-icon icon="bell" class="pwa-install-modal__feature-icon" />
                {{ t('pwa.install.featureNotifications') }}
              </li>
              <li>
                <font-awesome-icon icon="mobile-screen" class="pwa-install-modal__feature-icon" />
                {{ t('pwa.install.featureNative') }}
              </li>
            </ul>
          </div>

          <div class="pwa-install-modal__actions">
            <button class="btn btn-primary pwa-install-modal__cta" @click="install">
              <font-awesome-icon icon="download" />
              {{ t('pwa.install.install') }}
            </button>
            <button class="btn btn-outline-secondary" @click="onDismiss">
              {{ t('pwa.install.notNow') }}
            </button>
          </div>

          <label class="pwa-install-modal__never" for="pwa-never-show">
            <input id="pwa-never-show" v-model="neverShow" type="checkbox" />
            <span>{{ t('pwa.install.neverShow') }}</span>
          </label>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

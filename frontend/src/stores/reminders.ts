import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { useCarRequests } from '@/composables/useCarRequests'
import { reminderApi, type Reminder, type ReminderRequest } from '@/services/reminderApi'

/** The driver's own reminders for the car shown. */
export const useRemindersStore = defineStore('reminders', () => {
  const list = ref<Reminder[]>([])
  const loadError = ref<Error | null>(null)
  const actionError = ref<Error | null>(null)
  // The list belongs to one car: it is dropped when the user picks another.
  const { loading, forCar } = useCarRequests(() => {
    list.value = []
  })

  /** Soonest first, wherever a change put them. */
  const reminders = computed(() =>
    [...list.value].sort((a, b) => a.dueOn.localeCompare(b.dueOn) || a.id - b.id),
  )

  function replace(id: number, by: Reminder | null) {
    const others = list.value.filter((r) => r.id !== id)
    list.value = by ? [...others, by] : others
  }

  async function fetchReminders(vin: string) {
    await forCar(
      vin,
      loadError,
      () => reminderApi.list(vin),
      (answer) => {
        list.value = answer
      },
    )
  }

  /** Changes the reminder `id`, or makes a new one without it. */
  async function save(vin: string, id: number | null, fields: ReminderRequest) {
    await forCar(
      vin,
      actionError,
      () => (id === null ? reminderApi.create(vin, fields) : reminderApi.update(vin, id, fields)),
      (saved) => replace(saved.id, saved),
    )
  }

  /** Ticks it off: a repeating one moves to its next day, any other goes. */
  async function complete(vin: string, id: number) {
    await forCar(
      vin,
      actionError,
      () => reminderApi.done(vin, id),
      ({ next }) => replace(id, next),
    )
  }

  async function remove(vin: string, id: number) {
    await forCar(
      vin,
      actionError,
      () => reminderApi.delete(vin, id),
      () => replace(id, null),
    )
  }

  return { reminders, loading, loadError, actionError, fetchReminders, save, complete, remove }
})

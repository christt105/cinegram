import { onBeforeUnmount, ref } from 'vue'
import type { Ref } from 'vue'

/** The width below which the app uses its phone layout, matching the CSS breakpoint. */
export const PHONE_QUERY = '(max-width: 768px)'

/** True while the viewport matches the phone layout; follows resizes and rotations. */
export function useIsPhone(): Ref<boolean> {
  const query = window.matchMedia(PHONE_QUERY)
  const isPhone = ref(query.matches)
  const update = (event: MediaQueryListEvent) => { isPhone.value = event.matches }
  query.addEventListener('change', update)
  onBeforeUnmount(() => query.removeEventListener('change', update))
  return isPhone
}

/**
 * Stabil, 32-bites egész notification-id előállítása domain-GUID-okból.
 *
 * A @capacitor/local-notifications `id` mezője Androidon 32-bites int (lásd a plugin
 * típusdefinícióját: "On Android it's a 32-bit int"). Ez a service két FÜGGETLEN forrásból
 * ütemez natív értesítést (M5.1: új feed-elem a poll-loopból; M5.2: emlékeztető-tükrözés) -
 * a dedup/törlés mindkét névtérben a SAJÁT id-kkal kell, hogy dolgozzon, hogy a kettő
 * sose írja felül/törölje véletlenül egymás bejegyzéseit. A legfelső (31.) bitet a
 * névtér jelzésére tartjuk fenn, az alsó 30 bitet a hash tölti ki - az eredmény mindig
 * pozitív 31-bites egész (0..2147483647), biztonságosan Android `id`-ként használható.
 */
export type NotificationIdNamespace = 'unread-feed' | 'reminder';

const NAMESPACE_BIT: Record<NotificationIdNamespace, 0 | 1> = {
  'unread-feed': 0,
  reminder: 1,
};

/** FNV-1a — egyszerű, függőség nélküli, determinisztikus string-hash. */
function fnv1a(input: string): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < input.length; i++) {
    hash ^= input.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193);
  }
  return hash >>> 0;
}

/** `domainId`: a notification-feed-item vagy reminder GUID-ja. */
export function toLocalNotificationId(domainId: string, namespace: NotificationIdNamespace): number {
  const low30 = fnv1a(domainId) & 0x3fffffff;
  return low30 | (NAMESPACE_BIT[namespace] << 30);
}

/** Egy `LocalNotifications.getPending()`-ből kapott id melyik névtérből származik-e. */
export function isLocalNotificationIdInNamespace(
  notificationId: number,
  namespace: NotificationIdNamespace,
): boolean {
  return ((notificationId >>> 30) & 1) === NAMESPACE_BIT[namespace];
}

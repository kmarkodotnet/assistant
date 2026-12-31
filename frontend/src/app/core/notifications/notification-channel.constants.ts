/**
 * Egyetlen natív értesítési csatorna az M5-höz (08-android-port-terv-full.md, M5.1):
 * mind az előtér-poll (M5.1), mind az emlékeztető-ütemezés (M5.2) ugyanazt a csatornát
 * használja - a felhasználónak egy helyen ("Family OS") kell a rendszerbeállításokban
 * a Family OS-értesítéseket kezelnie, nincs értelme kettéválasztani.
 */
export const FAMILY_OS_NOTIFICATION_CHANNEL_ID = 'family-os-default';
export const FAMILY_OS_NOTIFICATION_CHANNEL_NAME = 'Family OS';
export const FAMILY_OS_NOTIFICATION_CHANNEL_DESCRIPTION =
  'Family OS alkalmazás-értesítések: új bejegyzések (napi összefoglaló, heti észrevétel, ' +
  'feladat/határidő-emlékeztetők).';

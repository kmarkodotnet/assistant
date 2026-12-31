import { describe, it, expect } from 'vitest';
import { toLocalNotificationId, isLocalNotificationIdInNamespace } from './local-notification-id.util';

describe('toLocalNotificationId', () => {
  it('determinisztikus — ugyanaz a GUID + névtér mindig ugyanazt az id-t adja', () => {
    const a = toLocalNotificationId('11111111-1111-1111-1111-111111111111', 'unread-feed');
    const b = toLocalNotificationId('11111111-1111-1111-1111-111111111111', 'unread-feed');
    expect(a).toBe(b);
  });

  it('két különböző GUID (jellemzően) különböző id-t ad ugyanabban a névtérben', () => {
    const a = toLocalNotificationId('11111111-1111-1111-1111-111111111111', 'unread-feed');
    const b = toLocalNotificationId('22222222-2222-2222-2222-222222222222', 'unread-feed');
    expect(a).not.toBe(b);
  });

  it('ugyanaz a GUID a két névtérben soha nem ad ugyanazt az id-t (nincs keresztezés M5.1 vs M5.2 dedup között)', () => {
    const guid = '33333333-3333-3333-3333-333333333333';
    const unread = toLocalNotificationId(guid, 'unread-feed');
    const reminder = toLocalNotificationId(guid, 'reminder');
    expect(unread).not.toBe(reminder);
  });

  it('mindig pozitív 31-bites egészet ad vissza (Android `id` mező biztonságos tartománya)', () => {
    const ids = ['a', 'b', 'c', 'guid-xyz', ''].flatMap(g => [
      toLocalNotificationId(g, 'unread-feed'),
      toLocalNotificationId(g, 'reminder'),
    ]);
    for (const id of ids) {
      expect(id).toBeGreaterThanOrEqual(0);
      expect(id).toBeLessThanOrEqual(2147483647);
      expect(Number.isInteger(id)).toBe(true);
    }
  });
});

describe('isLocalNotificationIdInNamespace', () => {
  it('egy "unread-feed" névtérben generált id csak arra a névtérre ad true-t', () => {
    const id = toLocalNotificationId('44444444-4444-4444-4444-444444444444', 'unread-feed');
    expect(isLocalNotificationIdInNamespace(id, 'unread-feed')).toBe(true);
    expect(isLocalNotificationIdInNamespace(id, 'reminder')).toBe(false);
  });

  it('egy "reminder" névtérben generált id csak arra a névtérre ad true-t', () => {
    const id = toLocalNotificationId('55555555-5555-5555-5555-555555555555', 'reminder');
    expect(isLocalNotificationIdInNamespace(id, 'reminder')).toBe(true);
    expect(isLocalNotificationIdInNamespace(id, 'unread-feed')).toBe(false);
  });
});

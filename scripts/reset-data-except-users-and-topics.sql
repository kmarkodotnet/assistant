-- Törli az ÖSSZES alkalmazás-adatot a family_os adatbázisból, KIVÉVE a
-- felhasználókat (user_account, family_member) és a témákat (topic).
--
-- Megtartott táblák: app.user_account, app.family_member, app.topic,
-- app.__ef_migrations_history (EF sajátja, sosem érintendő).
--
-- Minden más táblát ürít (dokumentumok, feladatok, határidők, jegyzetek,
-- emlékeztetők, pénzügyi/orvosi/garancia-rekordok, e-mailek, AI-jobok,
-- audit-log, mentett keresések, revokált session-ök, függő meghívók,
-- CÍMKÉK (tag/document_tag/note_tag — a "témák" ettől külön fogalom
-- ebben az appban), valamint a dokumentum/jegyzet-téma HOZZÁRENDELÉSEK
-- (document_topic/note_topic) — maguk a téma-DEFINÍCIÓK megmaradnak).
--
-- Ellenőrizve (2026-07-16): a megtartott 3 tábla egyikére sem mutat FK
-- egyik törlendő táblából SEM (csak fordítva — a törlendő táblák
-- hivatkoznak RÁJUK), úgyhogy a törlés biztonságos, nincs függőségi
-- ütközés. Használat:
--   docker exec -i assistant2-postgres-1 psql -U family_migrator -d family_os \
--     -f - < scripts/reset-data-except-users-and-topics.sql

BEGIN;

TRUNCATE TABLE
    app.ai_processing_job,
    app.audit_log,
    app.deadline,
    app.deadline_chunk,
    app.document,
    app.document_chunk,
    app.document_summary,
    app.document_tag,
    app.document_text,
    app.document_topic,
    app.email_message,
    app.financial_record,
    app.medical_record,
    app.note,
    app.note_chunk,
    app.note_tag,
    app.note_topic,
    app.notification_feed,
    app.pending_invite,
    app.reminder,
    app.revoked_session,
    app.saved_search,
    app.source,
    app.tag,
    app.task,
    app.task_chunk,
    app.warranty
RESTART IDENTITY CASCADE;

COMMIT;

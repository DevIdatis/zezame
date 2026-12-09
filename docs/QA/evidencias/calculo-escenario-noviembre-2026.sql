-- Escenario de cálculo QA (solo entorno aislado). Usuario: employee2.a@zezame.test
WITH u AS (SELECT id, organizationid FROM users WHERE email='employee2.a@zezame.test')
INSERT INTO time_entries (id, userid, organizationid, starttime, endtime, durationmin, description, type, isdeleted, createdat, updatedat)
SELECT gen_random_uuid(), u.id, u.organizationid, s::timestamptz, e::timestamptz,
       (EXTRACT(EPOCH FROM (e::timestamptz - s::timestamptz))/60)::int, d, t, false, now(), now()
FROM u, (VALUES
 ('2026-11-02 08:00:00+00','2026-11-02 12:00:00+00','QA trabajo 1',0),
 ('2026-11-02 12:00:00+00','2026-11-02 12:30:00+00','QA pausa 1',1),
 ('2026-11-02 12:30:00+00','2026-11-02 14:30:00+00','QA trabajo 2',0),
 ('2026-11-03 07:00:00+00','2026-11-03 10:15:00+00','QA trabajo 3',0),
 ('2026-11-03 10:15:00+00','2026-11-03 10:30:00+00','QA pausa 2',1),
 ('2026-11-10 23:30:00+00','2026-11-11 01:30:00+00','QA trabajo 4 cruza medianoche',0)
) v(s,e,d,t);

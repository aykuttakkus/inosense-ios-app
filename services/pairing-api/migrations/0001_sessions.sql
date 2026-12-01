-- Eşleşme oturumlarını tutan tek tablo (hand-only teslim başlangıç şeması).
-- rate_limits tablosu yok; cron ve scheduled cleanup yok.

CREATE TABLE sessions (
  session_id                TEXT    NOT NULL PRIMARY KEY,
  status                    TEXT    NOT NULL CHECK (status IN ('waiting', 'joined', 'ready', 'active')),
  pairing_token_hmac        TEXT    NOT NULL,
  web_token_hmac            TEXT    NOT NULL,
  phone_token_hmac          TEXT,
  connection_verifier       TEXT    NOT NULL,
  pairing_expires_at        TEXT    NOT NULL,
  active_started_at         TEXT,
  active_expires_at         TEXT,
  endpoint_host             TEXT,
  endpoint_port             INTEGER,
  endpoint_scheme           TEXT,
  endpoint_protocol_version INTEGER,
  created_at                TEXT    NOT NULL,

  -- active_started_at ve active_expires_at ikisi birden null veya dolu olmalı
  CHECK (
    (active_started_at IS NULL AND active_expires_at IS NULL)
    OR
    (active_started_at IS NOT NULL AND active_expires_at IS NOT NULL)
  ),

  -- Endpoint alanlarının dördü birden null veya birden dolu olmalı
  CHECK (
    (endpoint_host IS NULL AND endpoint_port IS NULL
      AND endpoint_scheme IS NULL AND endpoint_protocol_version IS NULL)
    OR
    (endpoint_host IS NOT NULL AND endpoint_port IS NOT NULL
      AND endpoint_scheme IS NOT NULL AND endpoint_protocol_version IS NOT NULL)
  ),

  CHECK (endpoint_port IS NULL OR (endpoint_port >= 1024 AND endpoint_port <= 65535)),
  CHECK (endpoint_scheme IS NULL OR endpoint_scheme = 'ws'),
  CHECK (
    endpoint_protocol_version IS NULL
    OR (typeof(endpoint_protocol_version) = 'integer' AND endpoint_protocol_version > 0)
  )
);

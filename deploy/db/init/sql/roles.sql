-- Two roles: dokoon_owner runs migrations (DDL); dokoon_app is what the API uses (row DML only).
-- psql variables: owner_password, app_password, dbname.
SELECT format('CREATE ROLE dokoon_owner LOGIN PASSWORD %L', :'owner_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dokoon_owner') \gexec

SELECT format('CREATE ROLE dokoon_app LOGIN PASSWORD %L', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dokoon_app') \gexec

CREATE EXTENSION IF NOT EXISTS postgis;

REVOKE ALL ON DATABASE :"dbname" FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
ALTER DATABASE :"dbname" OWNER TO dokoon_owner;
GRANT CONNECT ON DATABASE :"dbname" TO dokoon_app;

-- Applies to everything the migrations create later.
ALTER DEFAULT PRIVILEGES FOR ROLE dokoon_owner GRANT USAGE ON SCHEMAS TO dokoon_app;
ALTER DEFAULT PRIVILEGES FOR ROLE dokoon_owner GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO dokoon_app;
ALTER DEFAULT PRIVILEGES FOR ROLE dokoon_owner GRANT USAGE, SELECT ON SEQUENCES TO dokoon_app;

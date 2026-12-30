FROM restic/restic:0.20.0 AS restic

# Same major version as the database, so pg_dump and pg_restore always match it.
FROM postgres:18
RUN apt-get update \
  && apt-get install -y --no-install-recommends ca-certificates curl tzdata \
  && rm -rf /var/lib/apt/lists/*
COPY --from=restic /usr/bin/restic /usr/local/bin/restic
COPY --chmod=755 backup.sh /usr/local/bin/backup
COPY --chmod=755 restore.sh /usr/local/bin/restore
ENTRYPOINT ["backup"]
CMD ["schedule"]

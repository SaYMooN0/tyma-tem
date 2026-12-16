#!/bin/sh
set -eu
for topic in NewUserAdded TestPublicationRequested TestCreated SessionUpdated SessionFinished AttemptFinished MonitoringLogsGathered AttemptGraded; do
  /opt/kafka/bin/kafka-topics.sh --bootstrap-server kafka:9092 --create --if-not-exists \
    --topic "$topic" --partitions 4 --replication-factor 1
done

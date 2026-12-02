#!/bin/bash
# LocalStack READY hook: the messaging topology of E2 and E3 (docs/tasks/V0.md).
#
# This script is the ONLY queue definition of the development stack and of scenario A until the Terraform
# messaging module replaces it (M5). Every queue gets its attributes from the ONE shared block below, never
# per queue (EQ6). Consumer-side settings (long polling 20 s, batch of 10) live in SqsConsumerOptions.
#
# Topology:
#   E2: Command.StepN -> cmd-step-N; Response.Step1..6 -> orchestrator-responses
#   E3: Event.FineReceived -> evt-step-1; Event.StepNCompleted -> evt-step-(N+1) for N = 1..5;
#       Event.EarlyTermination -> evt-step-6   (the E3 order lives here, not in code)
# Each queue has its own DLQ <queue>-dlq, reached after maxReceiveCount receives.
set -euo pipefail

BUS="fines-bus"
SOURCE="fine-service"

# ---- shared attribute block (the only place these values exist) ------------------------------------
VISIBILITY_TIMEOUT_SECONDS=30
RECEIVE_WAIT_TIME_SECONDS=20
MAX_RECEIVE_COUNT=3
# -----------------------------------------------------------------------------------------------------

queue_arn() {
  local url
  url=$(awslocal sqs get-queue-url --queue-name "$1" --query QueueUrl --output text)
  awslocal sqs get-queue-attributes --queue-url "$url" --attribute-names QueueArn --query Attributes.QueueArn --output text
}

create_queue() {
  local name=$1 dlq_arn attributes
  awslocal sqs create-queue --queue-name "${name}-dlq" > /dev/null
  dlq_arn=$(queue_arn "${name}-dlq")
  attributes=$(mktemp)
  printf '{"VisibilityTimeout":"%s","ReceiveMessageWaitTimeSeconds":"%s","RedrivePolicy":"{\\"deadLetterTargetArn\\":\\"%s\\",\\"maxReceiveCount\\":\\"%s\\"}"}' \
    "$VISIBILITY_TIMEOUT_SECONDS" "$RECEIVE_WAIT_TIME_SECONDS" "$dlq_arn" "$MAX_RECEIVE_COUNT" > "$attributes"
  awslocal sqs create-queue --queue-name "$name" --attributes "file://${attributes}" > /dev/null
  rm -f "$attributes"
}

# route <rule name> <JSON array of detail-types> <target queue>
route() {
  local rule=$1 detail_types=$2 queue=$3
  awslocal events put-rule --name "$rule" --event-bus-name "$BUS" \
    --event-pattern "{\"source\":[\"${SOURCE}\"],\"detail-type\":${detail_types}}" > /dev/null
  awslocal events put-targets --rule "$rule" --event-bus-name "$BUS" \
    --targets "Id=${queue},Arn=$(queue_arn "$queue")" > /dev/null
}

awslocal events create-event-bus --name "$BUS" > /dev/null

for n in 1 2 3 4 5 6; do
  create_queue "cmd-step-${n}"
  create_queue "evt-step-${n}"
done
create_queue "orchestrator-responses"

# E2
for n in 1 2 3 4 5 6; do
  route "e2-command-step-${n}" "[\"Command.Step${n}\"]" "cmd-step-${n}"
done
route "e2-responses" '["Response.Step1","Response.Step2","Response.Step3","Response.Step4","Response.Step5","Response.Step6"]' "orchestrator-responses"

# E3
route "e3-fine-received" '["Event.FineReceived"]' "evt-step-1"
for n in 1 2 3 4 5; do
  route "e3-step-${n}-completed" "[\"Event.Step${n}Completed\"]" "evt-step-$((n + 1))"
done
route "e3-early-termination" '["Event.EarlyTermination"]' "evt-step-6"

touch /tmp/messaging-init-done # healthcheck marker of docker-compose.dev.yml
echo "messaging-init: done"

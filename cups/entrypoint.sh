#!/bin/bash
set -eu 

#stops unhandeled errors and refernces variables as errors

#what the script does
#first reads config from enviorment variables

QUEUE="${CUPS_QUEUE_NAME:-EpsonLabel}"
#use the variable if it is set and non-empty otherwise use the
#default value EpsonLabel

DEVICE_URI="${CUPS_DEVICE_URI:-lpd://192.168.88.93/PASSTHRU}"
#the path where cups forwards to for the physical print job

PPD=/opt/printuesi/EpsonLabel.ppd
#location of the printer description file PPD

PRINTING="${CUPS_ENABLE_PRINTING:-false}"
#controls wheather printing is permitted by default false so no accidental printing

case "$QUEUE" in
  ''|*[!a-zA-Z0-9_.-]*)
    echo "Invalid CUPS_QUEUE_NAME" >&2
    exit 2
    ;;
esac
#what this case does is comparing a value against pattern
#i am allowing letters, numbers, underscores, dots and hyphens

case "$DEVICE_URI" in
	lpd://*)
		:
		;;
	*)
		echo "CUPS_DEVICE_URI must be an lpd:// URI" >&2
		exit 2
		;;
esac

#verifies that the lpd:// URI path is valid and reachable

case "$PRINTING" in
	true|false)
		:
		;;
	*)
		echo "CUPS_ENABLE_PRINTING must be true or false" >&2
		exit 2
		;;
esac
#prevents ambigiuit in pringint config and only allows true or false

[ -s "$PPD" ] || {
	echo "Missing Epson PPD: $PPD" >&2
	exit 1
}
#chekcs for the PPD file that it exits and isnt empty

# Verify that the Epson filter exists and is executable.
FILTER="/opt/epson-inkjet-printer-cw-c6000c6500/cups/lib/filter/epson_inkjet_printer_filter"

[ -x "$FILTER" ] || {
    echo "Epson filter missing or not executable" >&2
    exit 1
}
#verifies the epson printer filter is present and executable

mkdir -p /run/cups /var/spool/cups /var/log/cups /etc/cups/ppd
# creates the directories needed for cups to run and store its data
#/run/cups runtime files
#/var/spool/cups temporary and pending print-job files
#/var/log/cups log files
#/etc/cups/ppd printer description files

/usr/sbin/cupsd -f &
#starts the cups printing service

cups_pid=$!
#contains the process ID of the most recently started background process

shutdown() {
	# Prevent traps from running again during cleanup.
    trap - EXIT INT TERM
	echo "Shutting down CUPS..." >&2
	kill -TERM "$cups_pid" 2>/dev/null || true
	wait "$cups_pid" 2>/dev/null || true
}

#stops CUPS daemon 
#first it requests graceful termination by sending SIGTERM
#second it waits for the termination and to give out exit status

trap shutdown EXIT
trap 'exit 0' INT TERM
#registers the shutdown function to be called when the script receives an INT or TERM signal

ready=false
#waits until cups is ready, this is inital readiness state

attempt=0
#number of readinnes attempts 

while [ "$attempt" -lt 30 ]; do
	if lpstat -r 2>/dev/null | grep -q 'scheduler is running'; then
		ready=true
		break
	fi
#retries for up to 30 attemps each unsuccesful sleeps one second
#first it asks CUPS if the scheduler is running
#when ready is true breaks the loop and continues with the script

	if ! kill -0 "$cups_pid" 2>/dev/null; then
		echo "CUPS process has exited unexpectedly" >&2
		wait "$cups_pid" || true
		exit 1
	fi

#checks weather the cups process still exists
#if the process no longer exists startup has failed
#if there is a cups process id stop the startup script

	attempt=$((attempt + 1))
#increase the attempt counter by one
	
	sleep 1
done

# If CUPS never became ready after 30 attempts,
# terminate startup rather than continuing with
# an unavailable printing service.

if [ "$ready" != true ]; then
    echo "CUPS did not become ready after 30 attempts" >&2
    exit 1
fi

echo "CUPS scheduler is ready."


# register or restore the epson printer queue


created=false

if lpstat -v "$QUEUE" >/dev/null 2>&1; then

    echo "Existing printer queue found: $QUEUE"

    current_device="$(lpstat -v "$QUEUE")"

    if [ "$current_device" != "device for $QUEUE: $DEVICE_URI" ]; then
        echo "Printer destination mismatch!" >&2
        echo "Existing: $current_device" >&2
        echo "Expected: $DEVICE_URI" >&2
        exit 1
    fi

    echo "Preserving existing printer configuration."

else

    echo "Creating Epson printer queue..."

    lpadmin \
        -p "$QUEUE" \
        -v "$DEVICE_URI" \
        -P "$PPD" \
        -o printer-is-shared=true \
        -o printer-error-policy=stop-printer

    created=true

    echo "Epson printer queue created successfully."

fi


# ===================================================
# CONTROL PRINTING STATE
# ===================================================

# If production printing is disabled:
# - Reject new jobs.
# - Stop the queue from processing jobs.

if [ "$PRINTING" = false ]; then

    cupsreject "$QUEUE"
    cupsdisable "$QUEUE"

    echo "Printing is disabled by configuration."

elif [ "$created" = true ]; then

    # This is the first initialization of the printer.
    # Printing has explicitly been enabled in Compose.
    #
    # Allow new print jobs and enable processing.

    cupsenable "$QUEUE"
    cupsaccept "$QUEUE"

    echo "New Epson printer queue enabled."

else

    # An existing printer queue was restored.
    #
    # Preserve its state. For example, if an operator
    # paused printing because the paper roll was wrong,
    # do not automatically override that decision.

    echo "Existing printer state preserved."

fi


# Display the printer's physical destination.
lpstat -v "$QUEUE"

# Display whether the printer is enabled or disabled.
lpstat -p "$QUEUE"

# Display whether new jobs are accepted.
lpstat -a "$QUEUE"

echo "Printuesi CUPS startup completed."

# Wait for the CUPS daemon to exit.
# When Docker stops the container, our signal traps
# will invoke the cleanup function.

wait "$cups_pid"

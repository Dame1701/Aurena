#!/bin/bash -e
# Standard pi-gen stage prerun: seed this stage's rootfs from the previous stage
# (the Lite stage2 output) before running our sub-steps.
if [ ! -d "${ROOTFS_DIR}" ]; then
	copy_previous
fi

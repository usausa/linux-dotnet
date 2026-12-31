namespace LinuxDotNet.Disk;

public enum DiskType
{
    Unknown = 0,
    // sd*: SCSI subsystem (includes SATA, SAS, USB storage)
    Scsi,
    // hd*: Legacy IDE block devices
    Ide,
    // nvme*: NVMe block devices
    Nvme,
    // mmcblk*: MMC/SD card block devices
    Mmc,
    // vd*, xvd*: Virtual I/O block devices (virtual machines)
    Virtual
}

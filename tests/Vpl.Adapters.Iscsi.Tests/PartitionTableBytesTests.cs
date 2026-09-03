using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The master boot record a device is created with.
/// </summary>
/// <remarks>
/// Byte arithmetic, so it is tested here rather than on the measurement machine.
/// That split is the whole reason the record is built by hand: everything decidable
/// without a device is decided where a test can reach it, and the live run is left
/// to answer only what a live run can.
///
/// These assertions read OFFSETS, not a whole expected array. A test comparing 512
/// bytes against a golden copy fails as one opaque difference and has to be rewritten
/// whenever anything moves; these say which field is wrong.
/// </remarks>
public sealed class PartitionTableBytesTests
{
    private static DeviceProperties Device(long sizeBytes, SectorSizeKind sectorSize) =>
        new() { SizeBytes = sizeBytes, SectorSize = sectorSize, Removable = true };

    [Fact]
    public void TheRecordIsOneSectorLongWhateverTheSectorSize()
    {
        byte[] native = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 1);
        byte[] fourK = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native4K), 1);
        byte[] emulated = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Emulated512), 1);

        // A fixed 512 byte buffer on a 4Kn device would leave the rest of sector zero
        // holding whatever was there before, because the write that carries this record
        // covers the whole sector. It is the BUFFER that grows, never the offsets of
        // the fields inside it.
        Assert.Equal(512, native.Length);
        Assert.Equal(4096, fourK.Length);

        // The name says whatever the sector size and there are three of them. 512e was
        // the one missing, which is the only one where the logical size this buffer
        // follows differs from the physical size it could have followed instead.
        Assert.Equal(512, emulated.Length);
    }

    [Fact]
    public void TheBootSignatureSitsAtOffset510WhateverTheSectorSize()
    {
        SectorSizeKind[] kinds =
            [SectorSizeKind.Native512, SectorSizeKind.Emulated512, SectorSizeKind.Native4K];

        foreach (SectorSizeKind kind in kinds)
        {
            byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, kind), 1);

            // Without this Windows reads sector zero as data and calls the disk raw.
            Assert.Equal(0x55, record[510]);
            Assert.Equal(0xAA, record[511]);
        }
    }

    [Fact]
    public void OnA4KnDeviceTheEndOfTheSectorIsNotTheSignatureSlot()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native4K), 1);

        // THE TEST THAT WOULD HAVE CAUGHT IT. Its neighbour above passes whether the
        // signature sits at 510 or at the end of the sector on a 512 byte device,
        // because there the two are the same place. Only a 4Kn device tells them
        // apart, and this project got that wrong for a fortnight with a green suite.
        //
        // Measured on the machine: with the signature at the end of a 4Kn sector
        // Windows reported PartitionStyle RAW and no partitions at all, while with it
        // at 510 the same device carried the partition this record declares, at offset
        // 1048576 and 15728640 bytes long.
        Assert.Equal(4096, record.Length);
        Assert.Equal(0x55, record[510]);
        Assert.Equal(0xAA, record[511]);
        Assert.Equal(0, record[4094]);
        Assert.Equal(0, record[4095]);
    }

    [Fact]
    public void TheDiskSignatureIsWrittenLittleEndianWhereWindowsLooksForIt()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 0x11223344);

        // Offset 0x1B8, four bytes. A zero signature makes Windows offer to write one,
        // which is a dialog appearing in the middle of somebody's test run.
        Assert.Equal(0x44, record[0x1B8]);
        Assert.Equal(0x33, record[0x1B9]);
        Assert.Equal(0x22, record[0x1BA]);
        Assert.Equal(0x11, record[0x1BB]);
    }

    [Fact]
    public void ThePartitionStartsOneMebibyteInAndRunsToTheEnd()
    {
        const long Size = 64 * 1024 * 1024;
        byte[] record = PartitionTableBytes.Build(Device(Size, SectorSizeKind.Native512), 1);

        // 1 MiB at 512 byte sectors is sector 2048 - the alignment every current tool
        // uses, and alignment rather than tradition: a partition starting at sector 63
        // straddles physical sectors on 512e and 4Kn.
        Assert.Equal(2048u, ReadUInt32(record, 0x1BE + 8));
        Assert.Equal((uint)((Size / 512) - 2048), ReadUInt32(record, 0x1BE + 12));
    }

    [Fact]
    public void TheAlignmentIsExpressedInSectorsRatherThanCopiedAsANumber()
    {
        const long Size = 64 * 1024 * 1024;
        byte[] record = PartitionTableBytes.Build(Device(Size, SectorSizeKind.Native4K), 1);

        // The same 1 MiB, which on 4Kn is 256 sectors rather than 2048. A record
        // reusing 2048 here would start the partition 8 MiB in and lose the space.
        Assert.Equal(256u, ReadUInt32(record, 0x1BE + 8));
        Assert.Equal((uint)((Size / 4096) - 256), ReadUInt32(record, 0x1BE + 12));
    }

    [Fact]
    public void ThePartitionTypeIsTheInstallableFileSystemOne()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 1);

        // 0x07 covers NTFS and exFAT both, which is what Windows itself writes for
        // either of them.
        Assert.Equal(0x07, record[0x1BE + 4]);
    }

    [Fact]
    public void ThePartitionIsNotMarkedBootable()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 1);

        // Nothing here is meant to be booted from, and the active flag would be a
        // claim about the device that is not true.
        Assert.Equal(0x00, record[0x1BE]);
    }

    [Fact]
    public void OnlyTheFirstOfTheFourEntriesIsUsed()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 1);

        // ADR-25: one primary partition, derived rather than chosen. A second entry
        // appearing here would be a layout nobody decided on.
        for (int entry = 1; entry < 4; entry++)
        {
            int offset = 0x1BE + (entry * 16);
            for (int index = 0; index < 16; index++)
            {
                Assert.Equal(0, record[offset + index]);
            }
        }
    }

    [Fact]
    public void ADeviceTooSmallForTheAlignmentGapGetsNoPartitionAtAll()
    {
        // Half a mebibyte cannot hold the gap plus a partition. A record claiming a
        // partition of negative length would be worse than none.
        DeviceProperties tiny = Device(512 * 1024, SectorSizeKind.Native512);

        Assert.False(PartitionTableBytes.FitsAPartition(tiny));

        byte[] record = PartitionTableBytes.Build(tiny, 1);
        Assert.Equal(0u, ReadUInt32(record, 0x1BE + 12));

        // Still a valid, empty partition table rather than a blank sector. Windows
        // shows the disk as uninitialised, which is the truth about it.
        Assert.Equal(0x55, record[510]);
        Assert.Equal(0xAA, record[511]);
    }

    [Fact]
    public void ChsFieldsFallBackToTheMaximumMarkerBeyondWhatTheyCanExpress()
    {
        // 64 GiB is far past what 1023 cylinders of 255 by 63 can address, so both
        // CHS triples carry the accepted marker. Tools that still read CHS report a
        // record with absurd values as damaged.
        byte[] record = PartitionTableBytes.Build(Device(64L * 1024 * 1024 * 1024, SectorSizeKind.Native512), 1);

        Assert.Equal(0xFE, record[0x1BE + 5]);
        Assert.Equal(0xFF, record[0x1BE + 6]);
        Assert.Equal(0xFF, record[0x1BE + 7]);
    }

    [Fact]
    public void ChsForTheFirstSectorIsComputedRatherThanFilledWithTheMarker()
    {
        byte[] record = PartitionTableBytes.Build(Device(64 * 1024 * 1024, SectorSizeKind.Native512), 1);

        // Sector 2048 with 255 heads and 63 sectors per track: cylinder 0, head 32,
        // sector 33. Well inside the range, so the marker would be wrong here - and a
        // builder that always wrote the marker would pass the test above while this
        // one is what notices.
        //
        // 2048 / 63 = 32 remainder 32, and the sector number is one based, so 33.
        Assert.Equal(32, record[0x1BE + 1]);
        Assert.Equal(33, record[0x1BE + 2]);
        Assert.Equal(0, record[0x1BE + 3]);
    }

    private static uint ReadUInt32(byte[] record, int offset) =>
        (uint)(record[offset]
            | (record[offset + 1] << 8)
            | (record[offset + 2] << 16)
            | (record[offset + 3] << 24));
    [Fact]
    public void TheDeclaredPartitionIsTheOneTheRecordWrites()
    {
        // 64 MiB at 512 bytes: the alignment gap is 2048 sectors and the partition is the
        // rest of the device.
        DeclaredPartition small =
            PartitionTableBytes.PartitionDeclaredBy(Device(64 * 1024 * 1024, SectorSizeKind.Native512))!.Value;

        Assert.Equal(2048L, small.FirstSector);
        Assert.Equal(1024L * 1024, small.OffsetBytes);
        Assert.Equal(63L * 1024 * 1024, small.SizeBytes);

        // The same one mebibyte gap on 4Kn is 256 sectors. The SECTOR figures move with
        // the sector size and the BYTE figures do not, which is the whole reason both
        // forms travel together.
        DeclaredPartition native =
            PartitionTableBytes.PartitionDeclaredBy(Device(64 * 1024 * 1024, SectorSizeKind.Native4K))!.Value;

        Assert.Equal(256L, native.FirstSector);
        Assert.Equal(small.OffsetBytes, native.OffsetBytes);
        Assert.Equal(small.SizeBytes, native.SizeBytes);
    }

    [Fact]
    public void ALayoutMatchingWhatWasWrittenIsAdopted()
    {
        DeviceProperties device = Device(64 * 1024 * 1024, SectorSizeKind.Native4K);
        DeclaredPartition declared = PartitionTableBytes.PartitionDeclaredBy(device)!.Value;

        ObservedLayout observed = ObservedLayout.Read("MBR", declared.OffsetBytes, declared.SizeBytes);

        Assert.True(PartitionTableBytes.LayoutAdopted(device, observed));
    }

    [Fact]
    public void TheWholeMediumFallbackIsNotAdoptedEvenThoughItStillReportsMbr()
    {
        // 🔴 THE SHAPE THAT WAS ACTUALLY MEASURED, and the reason the check compares
        // geometry rather than the partition style. A removable device whose table Windows
        // will not read comes back styled MBR, carrying one partition at offset zero that
        // spans the whole medium. Judging on the style would call this a success, and for
        // a fortnight every 4Kn device looked exactly like this.
        DeviceProperties device = Device(16 * 1024 * 1024, SectorSizeKind.Native4K);

        ObservedLayout observed = ObservedLayout.Read("MBR", 0, 16 * 1024 * 1024);

        Assert.False(PartitionTableBytes.LayoutAdopted(device, observed));
    }

    [Fact]
    public void ALayoutThatCouldNotBeReadIsNeitherAdoptedNorRefused()
    {
        DeviceProperties device = Device(64 * 1024 * 1024, SectorSizeKind.Native512);

        // 🔴 NULL, NOT FALSE. Failing to ask the system is a fact about this tool, while
        // false is an accusation about the device. A reader cannot recover the difference
        // once it has been collapsed.
        Assert.Null(PartitionTableBytes.LayoutAdopted(device, ObservedLayout.Unknown));
    }

    [Fact]
    public void ADeviceDeclaringNoPartitionIsAdoptedOnlyWhenNoneAppears()
    {
        DeviceProperties tiny = Device(512 * 1024, SectorSizeKind.Native512);

        Assert.Null(PartitionTableBytes.PartitionDeclaredBy(tiny));
        Assert.True(PartitionTableBytes.LayoutAdopted(tiny, ObservedLayout.Read("RAW", null, null)));

        // A partition nobody asked for is a disagreement like any other. Without this the
        // check would pass anything at all on a device too small to be partitioned.
        Assert.False(PartitionTableBytes.LayoutAdopted(tiny, ObservedLayout.Read("MBR", 0, 512 * 1024)));
    }

}

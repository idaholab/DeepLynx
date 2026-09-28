// app/(home)/lib/mapDtoToRecordTableRow.ts
import { QueryRecordViewResponseDto } from "@/shared/types/responseDTOs";
import { RecordTableRow } from "@/shared/types/types";

export function mapDtoToRecordTableRow(
    dto: QueryRecordViewResponseDto,
): RecordTableRow {
    return {
        ...dto,
        fileType: "",
        timeseries: undefined,
        fileSize: undefined,
        select: false,
        associatedRecords: undefined,
        archivedAt: dto.isArchived ? dto.lastUpdatedAt : null,
    };
}
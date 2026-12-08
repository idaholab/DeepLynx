// src/features/upload-center/components/RecordFieldsCard.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import type {
    ClassResponseDto,
    DataSourceResponseDto,
    ProjectResponseDto,
} from "@/shared/types/responseDTOs";
import {
    CheckCircleIcon,
    ExclamationCircleIcon,
} from "@heroicons/react/24/outline";
import { useState } from "react";
import {
    EMPTY_KEY_VALUE_PAIR,
    keyValuePairsToProperties,
    type KeyValuePair,
} from "./KeyValueEditor";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

/**
 * One-to-one with the fields in AddRecordModal. Everything is kept as raw
 * string input so the card stays a dumb controlled component; parse to the
 * CreateRecordRequestDto shape at submit time (see toCreateRecordDto below).
 */
export type RecordFields = {
    // Required
    name: string;

    // Optional – the backend uses the file name when left blank
    description: string;

    // Optional – the backend generates an original id when left blank
    originalId: string;
    classId: string; // integer if provided

    // Selected tag / sensitivity label names (sent as tags / sensitivity_labels)
    tags: string[];
    labels: string[];
    aiChatEnabled: boolean; // sent as the upload's `embed` flag

    // Optional key/value metadata properties (Step 4)
    metadataPairs: KeyValuePair[];
};

export const EMPTY_RECORD_FIELDS: RecordFields = {
    name: "",
    originalId: "",
    description: "",
    classId: "",
    tags: [],
    labels: [],
    aiChatEnabled: false,
    metadataPairs: [EMPTY_KEY_VALUE_PAIR],
};

type OptionalTab = "ids" | "meta";

interface RecordFieldsCardProps {
    value: RecordFields;
    onChange: (next: RecordFields) => void;

    /** Optional header shown above the fields, e.g. "Editing report.pdf · 1 of 3". */
    title?: string;
    subtitle?: string;

    /**
     * Project / data source selects. Omit both to hide the row (e.g. when the
     * selection already lives in ProjectResourceSelectors above the card).
     */
    projects?: ProjectResponseDto[] | { id: string | number; name: string }[];
    projectId?: string;
    onProjectChange?: (id: string) => void;
    dataSources?: DataSourceResponseDto[];
    dataSourceId?: string;
    onDataSourceChange?: (id: string) => void;
    isLoadingDataSources?: boolean;
    dataSourceError?: string | null;
    availableClasses?: ClassResponseDto[];
    isLoadingClasses?: boolean;

    /** When true, name/originalId/description/properties are not editable. */
    disabled?: boolean;
}

/* -------------------------------------------------------------------------- */
/*                               Helper Utils                                 */
/* -------------------------------------------------------------------------- */

const toOptionalInt = (text: string) => {
    const trimmed = text.trim();
    if (trimmed === "") return undefined;
    const n = Number(trimmed);
    return Number.isInteger(n) ? n : NaN;
};

/**
 * Converts the card's raw fields into the payload AddRecordModal builds.
 * Returns null when an optional id is not an int.
 */
export function toCreateRecordDto(fields: RecordFields) {
    const classId = toOptionalInt(fields.classId);
    if (Number.isNaN(classId)) return null;

    return {
        name: fields.name,
        description: fields.description,
        original_id: fields.originalId,
        properties: keyValuePairsToProperties(fields.metadataPairs),
        class_id: classId,
        tags: fields.tags,
        sensitivity_labels: fields.labels,
    };
}

export function isRecordFieldsComplete(fields: RecordFields) {
    return fields.name.trim() !== "";
}

/* -------------------------------------------------------------------------- */
/*                              RecordFieldsCard                              */
/* -------------------------------------------------------------------------- */

export default function RecordFieldsCard({
    value,
    onChange,
    title,
    subtitle,
    projects,
    projectId = "",
    onProjectChange,
    dataSources,
    dataSourceId = "",
    onDataSourceChange,
    isLoadingDataSources = false,
    dataSourceError,
    availableClasses = [],
    isLoadingClasses = false,
    disabled = false,
}: RecordFieldsCardProps) {
    const { t } = useLanguage();
    const [optionalTab, setOptionalTab] = useState<OptionalTab>("ids");

    const set = <K extends keyof RecordFields>(key: K, v: RecordFields[K]) =>
        onChange({ ...value, [key]: v });

    const showSelectors = !!projects || !!dataSources;

    const fieldBox =
        "flex min-w-0 flex-col rounded-xl border border-base-300/50 bg-base-200/10 p-3";
    const fieldLabel = "label-text text-base-content font-semibold";

    const renderStatus = (isComplete: boolean, isRequired = true) => {
        if (isComplete) {
            return <CheckCircleIcon className="size-5 text-success stroke-3" />;
        }
        if (!isRequired) {
            return <span className="badge badge-ghost badge-xs">-</span>;
        }
        return <ExclamationCircleIcon className="size-5 text-error stroke-3" />;
    };

    const counter = (len: number, max: number, warnAt: number) => (
        <span
            className={`text-xs self-end mt-1 ${len >= max
                ? "text-error"
                : len >= warnAt
                    ? "text-warning"
                    : "text-base-content/60"
                }`}
        >
            {len}/{max}
        </span>
    );

    const tabBtn = (tab: OptionalTab, label: string) => (
        <button
            type="button"
            className={`flex-1 px-3 py-2 text-xs md:text-sm ${optionalTab === tab
                ? "bg-base-100 font-semibold border-b-2 border-primary"
                : "text-base-content/70"
                }`}
            onClick={() => setOptionalTab(tab)}
        >
            {label}
        </button>
    );

    return (
        <div>
            <div className="flex flex-col gap-4">
                {/* ---------------------------------------------------------------- */}
                {/*                          Required Fields                         */}
                {/* ---------------------------------------------------------------- */}
                <div className="flex flex-col gap-2">
                    {/* Name */}
                    <div>
                        <label className="label">
                            <span className="label-text font-semibold uppercase">
                                {t.translations.RECORD_NAME} *
                            </span>
                        </label>
                        <input
                            type="text"
                            data-upload-field="name"
                            className={`input input-primary w-full ${value.name.trim() === "" ? "input-error" : ""}`}
                            maxLength={500}
                            placeholder={`${t.translations.NAME} *`}
                            aria-invalid={value.name.trim() === ""}
                            required
                            disabled={disabled}
                            value={value.name}
                            onChange={(e) => set("name", e.target.value)}
                        />
                    </div>

                    {/* Description */}
                    <label className="label">
                        <span className="label-text font-semibold uppercase">
                            {t.translations.DESCRIPTION}
                        </span>
                    </label>
                    <div>
                        <textarea
                            className="textarea textarea-primary w-full"
                            maxLength={250}
                            placeholder={t.translations.UPLOAD_CENTER_DESCRIPTION_PLACEHOLDER}
                            disabled={disabled}
                            value={value.description}
                            onChange={(e) => set("description", e.target.value)}
                        />
                        <span
                            className={`text-xs float-right ${value.description.length >= 250
                                ? "text-error"
                                : value.description.length >= 240
                                    ? "text-warning"
                                    : "text-base-content"
                                }`}
                        >
                            {value.description.length}/250
                        </span>
                    </div>
                    {/* Class */}
                    <div>
                        <label className="label">
                            <span className="label-text font-semibold uppercase">
                                {t.translations.CLASS}
                            </span>
                        </label>
                        <select
                            className="select select-primary w-full"
                            value={value.classId}
                            onChange={(e) => set("classId", e.target.value)}
                            disabled={disabled || isLoadingClasses || availableClasses.length === 0}
                        >
                            <option value="">
                                {isLoadingClasses
                                    ? t.translations.LOADING_CLASSES
                                    : availableClasses.length === 0
                                        ? t.translations.NO_CLASSES_AVAILABLE
                                        : t.translations.SELECT_CLASS}
                            </option>
                            {availableClasses.map((cls) => (
                                <option key={cls.id} value={String(cls.id)}>
                                    {cls.name}
                                </option>
                            ))}
                        </select>
                    </div>

                    {/* Original ID */}
                    <label className="label">
                        <span className="label-text font-semibold uppercase">
                            {t.translations.UPLOAD_CENTER_ORIGINAL_ID_SOURCE_ID}
                        </span>
                    </label>
                    <input
                        type="text"
                        placeholder={t.translations.UPLOAD_CENTER_ORIGINAL_ID_PLACEHOLDER}
                        className="input input-primary w-full"
                        disabled={disabled}
                        value={value.originalId}
                        onChange={(e) => set("originalId", e.target.value)}
                    />

                    {/* AI chat enabled */}
                    <div>
                        <label className="label">
                            <span className="label-text font-semibold uppercase">
                                {t.translations.UPLOAD_CENTER_MAKE_AVAILABLE_FOR_AI_CHAT}
                            </span>
                        </label>
                        <select
                            className="select select-primary w-full"
                            value={value.aiChatEnabled ? "true" : "false"}
                            onChange={(e) => set("aiChatEnabled", e.target.value === "true")}
                            disabled={disabled}
                        >
                            <option value="true">{t.translations.ON}</option>
                            <option value="false">{t.translations.OFF}</option>
                        </select>
                    </div>
                </div>
            </div>
        </div>
    );
}

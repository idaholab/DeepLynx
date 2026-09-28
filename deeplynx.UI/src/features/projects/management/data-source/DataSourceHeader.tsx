// src/app/(home)/project_management/[id]/data_source/DataSourceHeader.tsx
import { useLanguage } from "@/core/providers/Language";

type HeaderProps = {
  hideArchived: boolean;
  setHideArchived: (value: boolean | ((prev: boolean) => boolean)) => void;
};

const DataSourceHeader = ({ hideArchived, setHideArchived }: HeaderProps) => {
  const { t } = useLanguage();
  return (
    <div className="mb-6 flex items-center justify-between border-b border-base-300/50 pb-4">
      <div>
        <h2 className="text-2xl font-bold mb-2">{t.translations.DATA_SOURCES}</h2>
        <p className="text-base-content/70">
          {t.translations.MANAGE_CATALOG_DATA_SOURCES_FOR_THIS_PROJECT}
        </p>
      </div>
      <label className="flex items-center gap-2 cursor-pointer">
        <input
          type="checkbox"
          className="toggle toggle-primary"
          checked={hideArchived}
          onChange={() => setHideArchived((s) => !s)}
        />
        <span className="text-sm">{t.translations.HIDE_ARCHIVED}</span>
      </label>
    </div>
  );
};

export default DataSourceHeader;

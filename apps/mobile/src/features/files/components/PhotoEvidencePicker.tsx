import { Image } from 'expo-image';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import {
  Button,
  Icon,
  ProgressBar,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  type StatusName,
  Text,
} from '@/components/ui';
import { colors, radius } from '@/design/tokens';
import {
  completeFileUpload,
  createFileUpload,
  fetchFileMetadata,
  linkFileToEntity,
  uploadBytesToPresignedUrl,
} from '@/features/files/api';
import {
  MediaPermissionError,
  pickPhotoFromCamera,
  pickPhotoFromGallery,
  type PreparedPhoto,
} from '@/features/files/media';
import {
  type AttachmentUploadStatus,
  type PhotoAttachment,
  runPhotoUploadLifecycle,
} from '@/features/files/upload-manager';

export interface PhotoEvidencePickerProps {
  projectId: string | null;
  entityType?: string;
  entityId?: string;
  linkRole?: string;
  attachments: readonly PhotoAttachment[];
  onChange: (updater: (prev: PhotoAttachment[]) => PhotoAttachment[]) => void;
}

const STATUS_BADGE_MAP: Record<AttachmentUploadStatus, StatusName> = {
  preparing: 'inProgress',
  uploading: 'inProgress',
  completing: 'inProgress',
  scanning: 'atRisk',
  available: 'onTrack',
  linking: 'inProgress',
  linked: 'onTrack',
  failed: 'blocked',
  cancelled: 'neutral',
};

export function PhotoEvidencePicker({
  projectId,
  entityType,
  entityId,
  linkRole,
  attachments,
  onChange,
}: PhotoEvidencePickerProps) {
  const { t } = useTranslation();
  const [permissionError, setPermissionError] = useState<string | null>(null);
  const controllersRef = useRef<Map<string, AbortController>>(new Map());
  const nextIdRef = useRef(0);

  const startUpload = (attachment: PhotoAttachment) => {
    const controller = new AbortController();
    controllersRef.current.set(attachment.localId, controller);

    void runPhotoUploadLifecycle(
      attachment,
      {
        createUpload: createFileUpload,
        putBytes: uploadBytesToPresignedUrl,
        completeUpload: completeFileUpload,
        getMetadata: fetchFileMetadata,
        linkFile: linkFileToEntity,
      },
      {
        projectId,
        entityType,
        entityId,
        linkRole,
        signal: controller.signal,
        onUpdate: (patch) => {
          onChange((prev) =>
            prev.map((item) =>
              item.localId === attachment.localId ? { ...item, ...patch } : item,
            ),
          );
        },
      },
    ).finally(() => {
      controllersRef.current.delete(attachment.localId);
    });
  };

  const handlePreparedPhoto = (photo: PreparedPhoto | null) => {
    if (!photo) return;
    setPermissionError(null);

    nextIdRef.current += 1;
    const newItem: PhotoAttachment = {
      localId: `photo-${nextIdRef.current}`,
      uri: photo.uri,
      fileName: photo.fileName,
      contentType: photo.contentType,
      sizeBytes: photo.sizeBytes,
      sha256: photo.sha256,
      status: 'preparing',
      progress: 0,
      fileId: null,
      bytesUploaded: false,
      uploadCompleted: false,
      linked: false,
      error: null,
    };

    onChange((prev) => [...prev, newItem]);
    startUpload(newItem);
  };

  const handlePick = async (source: 'camera' | 'gallery') => {
    try {
      setPermissionError(null);
      const photo =
        source === 'camera' ? await pickPhotoFromCamera() : await pickPhotoFromGallery();
      handlePreparedPhoto(photo);
    } catch (err) {
      if (err instanceof MediaPermissionError) {
        setPermissionError(err.message);
      } else {
        setPermissionError(err instanceof Error ? err.message : t('files.failed'));
      }
    }
  };

  const handleCancel = (localId: string) => {
    controllersRef.current.get(localId)?.abort();
  };

  const handleRemove = (localId: string) => {
    controllersRef.current.get(localId)?.abort();
    onChange((prev) => prev.filter((item) => item.localId !== localId));
  };

  return (
    <SectionContainer title={t('files.title')}>
      <View className="flex-row gap-3">
        <View className="flex-1">
          <Button
            label={t('files.takePhoto')}
            variant="secondary"
            size="compact"
            testID="site-request-photo-camera"
            onPress={() => {
              void handlePick('camera');
            }}
          />
        </View>
        <View className="flex-1">
          <Button
            label={t('files.chooseGallery')}
            variant="secondary"
            size="compact"
            testID="site-request-photo-gallery"
            onPress={() => {
              void handlePick('gallery');
            }}
          />
        </View>
      </View>

      {permissionError ? (
        <SolidSurface
          style={{
            padding: 12,
            borderColor: colors.danger,
            backgroundColor: colors.dangerTint,
          }}
        >
          <View className="flex-row items-center gap-2">
            <Icon name="warning" size={16} color={colors.danger} />
            <Text variant="caption" tone="danger" className="flex-1">
              {permissionError}
            </Text>
          </View>
        </SolidSurface>
      ) : null}

      {attachments.length === 0 ? (
        <SolidSurface style={{ padding: 14 }}>
          <Text variant="footnote" tone="muted">
            {t('files.empty')}
          </Text>
        </SolidSurface>
      ) : (
        <View className="gap-2.5">
          {attachments.map((item) => {
            const isActive =
              item.status === 'preparing' ||
              item.status === 'uploading' ||
              item.status === 'completing' ||
              item.status === 'scanning' ||
              item.status === 'linking';

            return (
              <SolidSurface
                key={item.localId}
                testID="site-request-photo-tile"
                style={{ padding: 12 }}
              >
                <View className="flex-row items-center gap-3">
                  <Image
                    source={{ uri: item.uri }}
                    style={{
                      width: 52,
                      height: 52,
                      borderRadius: radius.chip,
                      backgroundColor: colors.sunken,
                    }}
                    contentFit="cover"
                  />

                  <View className="flex-1 gap-1.5">
                    <View className="flex-row items-center justify-between gap-2">
                      <Text variant="footnote" numberOfLines={1} className="flex-1">
                        {item.fileName}
                      </Text>
                      <StatusBadge
                        status={STATUS_BADGE_MAP[item.status]}
                        label={t(`files.${item.status}`)}
                        size="compact"
                      />
                    </View>

                    {item.status === 'uploading' ? (
                      <ProgressBar value={Math.round(item.progress * 100)} height={6} />
                    ) : null}

                    {item.error ? (
                      <Text variant="caption" tone="danger" numberOfLines={2}>
                        {item.error}
                      </Text>
                    ) : null}

                    <View className="flex-row items-center gap-2 pt-0.5">
                      {isActive ? (
                        <Button
                          label={t('action.cancel')}
                          variant="secondary"
                          size="compact"
                          onPress={() => handleCancel(item.localId)}
                        />
                      ) : null}

                      {item.status === 'failed' || item.status === 'cancelled' ? (
                        <Button
                          label={t('action.retry')}
                          variant="primary"
                          size="compact"
                          onPress={() => startUpload(item)}
                        />
                      ) : null}

                      {!isActive ? (
                        <Button
                          label={t('files.remove')}
                          variant="secondary"
                          size="compact"
                          onPress={() => handleRemove(item.localId)}
                        />
                      ) : null}
                    </View>
                  </View>
                </View>
              </SolidSurface>
            );
          })}
        </View>
      )}
    </SectionContainer>
  );
}

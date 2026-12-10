import * as Crypto from 'expo-crypto';
import * as ImageManipulator from 'expo-image-manipulator';
import * as ImagePicker from 'expo-image-picker';

export interface PreparedPhoto {
  uri: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  sha256: string;
}

export class MediaPermissionError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'MediaPermissionError';
  }
}

async function computeSha256Hex(uri: string): Promise<{ sha256: string; sizeBytes: number }> {
  const response = await fetch(uri);
  const buffer = await response.arrayBuffer();
  const bytes = new Uint8Array(buffer);
  const digestBytes = await Crypto.digest(Crypto.CryptoDigestAlgorithm.SHA256, bytes);
  const hashArray = Array.from(new Uint8Array(digestBytes));
  const sha256 = hashArray.map((b) => b.toString(16).padStart(2, '0')).join('');
  return { sha256, sizeBytes: bytes.byteLength };
}

export async function preparePhotoAsset(
  uri: string,
  originalName?: string | null,
): Promise<PreparedPhoto> {
  const manipulated = await ImageManipulator.manipulateAsync(
    uri,
    [{ resize: { width: 1600 } }],
    { compress: 0.8, format: ImageManipulator.SaveFormat.JPEG },
  );

  const { sha256, sizeBytes } = await computeSha256Hex(manipulated.uri);
  const fallbackName = `site-photo-${Date.now()}.jpg`;
  const cleanName = originalName?.trim()
    ? originalName.replace(/\.[^.]+$/, '.jpg')
    : fallbackName;

  return {
    uri: manipulated.uri,
    fileName: cleanName,
    contentType: 'image/jpeg',
    sizeBytes,
    sha256,
  };
}

export async function pickPhotoFromCamera(): Promise<PreparedPhoto | null> {
  const perm = await ImagePicker.requestCameraPermissionsAsync();
  if (!perm.granted) {
    throw new MediaPermissionError('Camera permission is required to capture site photos.');
  }

  const result = await ImagePicker.launchCameraAsync({
    mediaTypes: ['images'],
    quality: 0.9,
  });

  if (result.canceled || !result.assets[0]) {
    return null;
  }

  const asset = result.assets[0];
  return preparePhotoAsset(asset.uri, asset.fileName);
}

export async function pickPhotoFromGallery(): Promise<PreparedPhoto | null> {
  const perm = await ImagePicker.requestMediaLibraryPermissionsAsync();
  if (!perm.granted) {
    throw new MediaPermissionError('Photo library permission is required to attach site photos.');
  }

  const result = await ImagePicker.launchImageLibraryAsync({
    mediaTypes: ['images'],
    quality: 0.9,
  });

  if (result.canceled || !result.assets[0]) {
    return null;
  }

  const asset = result.assets[0];
  return preparePhotoAsset(asset.uri, asset.fileName);
}

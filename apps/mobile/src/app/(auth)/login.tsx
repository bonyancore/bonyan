import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  KeyboardAvoidingView,
  Platform,
  ScrollView,
  View,
} from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  Button,
  FormSection,
  Icon,
  PressableScale,
  SolidSurface,
  Text,
  TextField,
} from '@/components/ui';
import { ApiError, NetworkError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { changeLanguage } from '@/core/i18n';
import { usePreferences } from '@/core/preferences/store';
import { colors, radius } from '@/design/tokens';
import { authSession } from '@/features/auth/session';

export default function LoginScreen() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const sessionNotice = useAuthStore((s) => s.sessionNotice);
  const clearSessionNotice = useAuthStore((s) => s.clearSessionNotice);

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [mfaCode, setMfaCode] = useState('');
  const [showMfa, setShowMfa] = useState(false);

  const [emailError, setEmailError] = useState<string | undefined>();
  const [passwordError, setPasswordError] = useState<string | undefined>();
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const mapLoginError = (error: unknown): string => {
    if (error instanceof NetworkError) {
      return t('auth.networkError');
    }
    if (error instanceof ApiError) {
      const code = error.code ?? '';
      if (code === 'platform.invalid_credentials' || error.status === 401) {
        return t('auth.invalidCredentials');
      }
      if (code === 'platform.account_locked' || error.status === 423) {
        return t('auth.accountLocked');
      }
      if (code === 'platform.tenant_suspended' || error.status === 403) {
        return t('auth.tenantSuspended');
      }
      return error.message;
    }
    return t('auth.networkError');
  };

  const handleSubmit = async () => {
    const trimmedEmail = email.trim();
    let hasError = false;

    if (!trimmedEmail) {
      setEmailError(t('auth.emailRequired'));
      hasError = true;
    } else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmedEmail)) {
      setEmailError(t('auth.emailInvalid'));
      hasError = true;
    } else {
      setEmailError(undefined);
    }

    if (!password) {
      setPasswordError(t('auth.passwordRequired'));
      hasError = true;
    } else {
      setPasswordError(undefined);
    }

    if (hasError) return;

    setFormError(null);
    clearSessionNotice();
    setSubmitting(true);

    try {
      await authSession.login({
        email: trimmedEmail,
        password,
        mfaCode: mfaCode.trim() ? mfaCode.trim() : undefined,
      });
    } catch (error) {
      setFormError(mapLoginError(error));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      className="flex-1"
      style={{ backgroundColor: colors.background }}
    >
      <ScrollView
        contentContainerClassName="flex-grow justify-between px-5"
        contentContainerStyle={{
          paddingTop: insets.top + 16,
          paddingBottom: insets.bottom + 24,
        }}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        <View className="gap-6">
          <View className="flex-row items-center justify-between">
            <View className="flex-row items-center gap-2.5">
              <View
                style={{
                  width: 36,
                  height: 36,
                  borderRadius: radius.control,
                  backgroundColor: colors.action,
                  alignItems: 'center',
                  justifyContent: 'center',
                }}
              >
                <Icon name="projects" size={20} color={colors.onAction} strokeWidth={2.2} />
              </View>
              <View>
                <Text variant="headline">{t('app.name')}</Text>
                <Text variant="caption" tone="muted">
                  {t('app.tagline')}
                </Text>
              </View>
            </View>

            <PressableScale
              onPress={() => changeLanguage(language === 'en' ? 'ar' : 'en')}
              className="rounded-chip border border-line bg-surface px-3 py-2"
              accessibilityRole="button"
              accessibilityLabel={t('settings.language')}
            >
              <Text variant="caption" tone="soft" style={{ fontWeight: '600' }}>
                {language === 'en' ? t('settings.switchToArabic') : t('settings.switchToEnglish')}
              </Text>
            </PressableScale>
          </View>

          <View className="gap-1.5 pt-2">
            <Text variant="title1">{t('auth.title')}</Text>
            <Text variant="body" tone="soft">
              {t('auth.subtitle')}
            </Text>
          </View>

          {sessionNotice === 'session_expired' ? (
            <SolidSurface
              style={{
                padding: 14,
                borderColor: colors.warning,
                backgroundColor: colors.warningTint,
              }}
            >
              <View className="flex-row items-center gap-2.5">
                <Icon name="alertCircle" size={18} color={colors.warning} />
                <Text variant="footnote" tone="warning" className="flex-1">
                  {t('auth.sessionExpired')}
                </Text>
              </View>
            </SolidSurface>
          ) : null}

          {formError ? (
            <SolidSurface
              style={{
                padding: 14,
                borderColor: colors.danger,
                backgroundColor: colors.dangerTint,
              }}
            >
              <View className="flex-row items-center gap-2.5">
                <Icon name="warning" size={18} color={colors.danger} />
                <Text variant="footnote" tone="danger" className="flex-1">
                  {formError}
                </Text>
              </View>
            </SolidSurface>
          ) : null}

          <FormSection title={t('action.signIn')}>
            <TextField
              label={t('auth.emailLabel')}
              testID="auth-email"
              value={email}
              onChangeText={(val) => {
                setEmail(val);
                if (emailError) setEmailError(undefined);
              }}
              placeholder={t('auth.emailPlaceholder')}
              keyboardType="email-address"
              autoCapitalize="none"
              autoCorrect={false}
              autoComplete="email"
              returnKeyType="next"
              error={emailError}
            />

            <TextField
              label={t('auth.passwordLabel')}
              testID="auth-password"
              value={password}
              onChangeText={(val) => {
                setPassword(val);
                if (passwordError) setPasswordError(undefined);
              }}
              placeholder={t('auth.passwordPlaceholder')}
              secureTextEntry
              autoCapitalize="none"
              autoCorrect={false}
              autoComplete="password"
              returnKeyType="done"
              onSubmitEditing={() => {
                void handleSubmit();
              }}
              error={passwordError}
            />

            {showMfa ? (
              <TextField
                label={t('auth.mfaLabel')}
                value={mfaCode}
                onChangeText={setMfaCode}
                placeholder={t('auth.mfaPlaceholder')}
                keyboardType="number-pad"
                autoCapitalize="none"
                returnKeyType="done"
                onSubmitEditing={() => {
                  void handleSubmit();
                }}
              />
            ) : (
              <PressableScale
                onPress={() => setShowMfa(true)}
                accessibilityRole="button"
                className="self-start py-1"
              >
                <Text variant="caption" tone="action">
                  {t('auth.mfaLabel')}
                </Text>
              </PressableScale>
            )}

            <View className="pt-2">
              <Button
                label={submitting ? t('action.signingIn') : t('action.signIn')}
                variant="primary"
                loading={submitting}
                testID="auth-submit"
                onPress={() => {
                  void handleSubmit();
                }}
              />
            </View>
          </FormSection>
        </View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

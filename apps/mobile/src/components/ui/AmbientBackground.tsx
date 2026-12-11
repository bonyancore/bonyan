import { StyleSheet, View } from 'react-native';
import Svg, { Defs, RadialGradient, Rect, Stop } from 'react-native-svg';

import { ambient, colors } from '@/design/tokens';

const GLACIER_SIZE = 420;
const EMBER_SIZE = 380;
const GLACIER_OPACITY = 0.22;
const EMBER_OPACITY = 0.14;

function Glow({
  size,
  color,
  opacity,
  style,
}: {
  size: number;
  color: string;
  opacity: number;
  style: object;
}) {
  return (
    <View style={[styles.glow, { width: size, height: size }, style]}>
      <Svg width={size} height={size}>
        <Defs>
          <RadialGradient id="glow" cx="50%" cy="50%" r="50%">
            <Stop offset="0" stopColor={color} stopOpacity={opacity} />
            <Stop offset="1" stopColor={color} stopOpacity={0} />
          </RadialGradient>
        </Defs>
        <Rect x="0" y="0" width={size} height={size} fill="url(#glow)" />
      </Svg>
    </View>
  );
}

export function AmbientBackground() {
  return (
    <View pointerEvents="none" style={StyleSheet.absoluteFill}>
      <Glow
        size={GLACIER_SIZE}
        color={ambient.glacier}
        opacity={GLACIER_OPACITY}
        style={styles.glacier}
      />
      <Glow
        size={EMBER_SIZE}
        color={ambient.ember}
        opacity={EMBER_OPACITY}
        style={styles.ember}
      />
    </View>
  );
}

const styles = StyleSheet.create({
  glow: {
    position: 'absolute',
  },
  glacier: {
    top: -120,
    end: -120,
  },
  ember: {
    top: 340,
    start: -140,
  },
  background: {
    backgroundColor: colors.background,
  },
});

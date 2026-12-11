const { defineConfig } = require('eslint/config');
const expo = require('eslint-config-expo/flat');

module.exports = defineConfig([
  expo,
  { ignores: ['dist/*', '.expo/*'] },
  {
    files: ['src/core/api/config.ts'],
    rules: { '@typescript-eslint/no-require-imports': 'off' },
  },
]);

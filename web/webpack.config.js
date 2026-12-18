const path = require("path");
const MiniCssExtractPlugin = require("mini-css-extract-plugin");
const CssMinimizerPlugin = require("css-minimizer-webpack-plugin");

module.exports = (env, argv) => {
  const mode = argv.mode || "development";

  return {
    entry: [
      "./main.ts",
      "./css/main.less"
    ],
    mode: mode,
    // The host's content security policy doesn't allow eval, which webpack's default source maps for development use.
    devtool: (mode === "development" ? "source-map" : false),
    module: {
      rules: [
        {
          test: /\.tsx?$/,
          use: 'ts-loader'
        },
        {
          test: /\.less$/i,
          use: [
            MiniCssExtractPlugin.loader,
            {
              loader: 'css-loader',
              options: {
                  url: false,
              },
            },
            {
              loader: "less-loader",
              options: {
              }
            }
          ],
        },
        {
          test: /\.js$/,
          enforce: 'pre',
          use: ['source-map-loader'],
        },
        {
          test: /\.m?js$/,
          resolve: {
            fullySpecified: false,
          },
        },
        
      ],
    },
    ignoreWarnings: [/Failed to parse source map/],
    resolve: {
      extensions: ['.tsx', '.ts', '.js'],
    },
    output: {
      filename: "./js/main.js",
      // A production build writes no source map, so without this it would leave behind the one from an earlier
      // development build.
      clean: true
    },
    watchOptions: {
      poll: true
    },
    performance: {
      hints: false
    },
    plugins:[
      new MiniCssExtractPlugin({
          filename: "./css/[name].css"
      }),
    ],
    optimization: {
      minimizer: [
        '...',
        new CssMinimizerPlugin(),
      ],
      minimize: true,
    }
  }
};
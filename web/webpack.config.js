const webpack = require("webpack");
const path = require("path");

module.exports = (env, argv) => {
  const mode = argv.mode || "development";

  // webpack-cli sets env.WEBPACK_SERVE for "webpack serve" only. A build does not load dev-server.mjs, which
  // holds the webpack-dev-server options.
  const devServer = env.WEBPACK_SERVE ? require("./dev-server.mjs").default : undefined;

  return {
    entry: [
      "./main.ts",
      "./css/main.less"
    ],
    mode: mode,
    devServer: devServer,
    module: {
      rules: [
        {
          test: /\.tsx?$/,
          // ts-loader runs in transpile-only mode: it compiles each file to JavaScript and does no type checking.
          // Type checking is a separate step, "npm run check", which every build script of package.json runs
          // before webpack: tsc checks the sources, the generated API client and the unit tests as one project
          // (tsconfig.json). If ts-loader checked the types, the unit tests, which are not in the bundle, would
          // still need a tsc run, and that run would check the sources a second time.
          loader: 'ts-loader',
          options: {
            transpileOnly: true
          }
        },
        {
          // less-loader compiles the LESS sources to CSS, and the built-in CSS support of webpack ("css/auto")
          // writes the result to css/main.css (output.cssFilename): the stylesheet needs no css-loader and no
          // mini-css-extract-plugin. "url: false" makes webpack leave every url() as written. The URLs are
          // relative to css/main.css and point to the fonts and images in wwwroot, which are static files and
          // not modules of the bundle.
          test: /\.less$/i,
          use: ["less-loader"],
          type: "css/auto",
          parser: {
            url: false
          }
        },
        {
          test: /\.js$/,
          extractSourceMap: true
        },
        {
          test: /\.m?js$/,
          resolve: {
            fullySpecified: false,
          },
        },
        
      ],
    },
    resolve: {
      extensions: ['.tsx', '.ts', '.js'],
    },
    output: {
      // Without --output-path the bundle goes to artifacts/web at the repository root, which git ignores.
      path: path.resolve(__dirname, "..", "artifacts", "web"),
      filename: "./js/main.js",
      cssFilename: "./css/[name].css"
    },
    watchOptions: {
      poll: true
    },
    performance: {
      hints: false
    },
    plugins:[
      new webpack.DefinePlugin({
        'process.env.MODE': JSON.stringify(mode)
      }),
    ],
    optimization: {
      // The stylesheet is not minified, because the CSS minimizer of webpack 5.112.2 breaks it. From
      // "background: #fff url(...)", in the rule of the select elements, it writes "background:#fffurl(...)",
      // without the space between the color and the image. That declaration is invalid CSS: the browser ignores
      // it, and the select elements lose their background image, which is their arrow. Before turning the
      // minimizer on again, compare the screenshots of the two bundles with
      // "npm run screens" (window-tests/screens.mts).
      //
      // An object here also sets optimization.minimize to true in every mode, so the JavaScript minimizer runs
      // on the development bundle as well as on the release bundle.
      minimize: {
        css: false
      }
    }
  }
};
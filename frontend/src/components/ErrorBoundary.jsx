import React from 'react';

export default class ErrorBoundary extends React.Component {
  constructor(props) {
    super(props);
    this.state = { hasError: false, errorMessage: '' };
  }

  static getDerivedStateFromError(error) {
    return {
      hasError: true,
      errorMessage: error?.message || 'An unexpected error occurred in the interface.',
    };
  }

  componentDidCatch(error, info) {
    console.error('UI ErrorBoundary caught an error:', error, info);
  }

  handleReload = () => {
    this.setState({ hasError: false, errorMessage: '' });
  };

  render() {
    if (this.state.hasError) {
      return (
        <div className="container" style={{ marginTop: '3rem' }}>
          <div className="alert alert-error">
            <div>
              <strong>Something went wrong while rendering the page.</strong>
              <p style={{ margin: '0.5rem 0 0' }}>{this.state.errorMessage}</p>
            </div>
            <button type="button" className="btn btn-secondary" onClick={this.handleReload}>
              Try Again
            </button>
          </div>
        </div>
      );
    }

    return this.props.children;
  }
}
